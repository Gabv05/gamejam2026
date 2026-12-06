using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Hand IK for ledge hangs (Humanoid Animator IK; the controller's base layer must have IK Pass on, like <see cref="PlayerFootIK"/>).
    /// While <see cref="PlayerLedgeClimb"/> grabs, hangs, shimmies and turns corners, each hand is pulled onto the ledge-top surface a little in from the lip,
    /// at shoulder width, palm flat and fingers pointing away from the wall. The weight blends in during the grab and out as the climb-up lifts the body.
    /// Shimmy: each hand stays planted and steps forward (with a small lift) when the body has moved far enough from it, one hand at a time.
    /// Around a corner the hands simply follow the turning ledge frame. Targets that would hang over the ledge end are pulled back onto the surface.
    /// Visual only: it never moves the CharacterController. Foot IK is released while hanging, so the two never write the same goal.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class PlayerHandIK : MonoBehaviour
    {
        [Header("Links (auto-found when empty)")]
        [SerializeField] PlayerLedgeClimb ledgeClimb;

        [SerializeField] bool applyIK = true;

        [Header("Target on the ledge top")]
        [Tooltip("Half the distance between the hands along the ledge, metres.")]
        [SerializeField, Min(0.05f)] float shoulderHalfWidth = 0.2f;
        [Tooltip("How far in from the lip (towards the wall depth) the wrist sits, metres.")]
        [SerializeField, Min(0f)] float insetFromLip = 0.06f;
        [Tooltip("Wrist height above the top surface so the flat palm rests on it, metres.")]
        [SerializeField] float wristAboveSurface = 0.04f;
        [SerializeField, Range(0f, 1f)] float rotationWeight = 1f;

        [Header("Fingers (rigs with finger bones)")]
        [Tooltip("The hand IK lays the palm flat on the ledge top. A rig whose rest pose has curled fingers (the Canopy Scout) would otherwise push the fingertips into the stone, " +
                 "so while the hand IK is active the finger joints are straightened by this fraction (0 = leave as animated, 1 = straight). Rigs without finger bones are unaffected.")]
        [SerializeField, Range(0f, 1f)] float straightenFingers = 0.9f;

        [Header("Blend")]
        [SerializeField, Min(0.01f)] float blendInTime = 0.2f;
        [SerializeField, Min(0.01f)] float blendOutTime = 0.12f;

        [Header("Shimmy hand steps")]
        [Tooltip("A planted hand steps when the body has moved this far from it, metres.")]
        [SerializeField, Min(0.05f)] float stepDistance = 0.2f;
        [Tooltip("The step lands this far ahead of the ideal spot, metres.")]
        [SerializeField, Min(0f)] float stepLead = 0.1f;
        [SerializeField, Min(0.05f)] float stepTime = 0.2f;
        [Tooltip("Height the hand lifts above the surface mid step, metres.")]
        [SerializeField, Min(0f)] float stepLift = 0.07f;

        // Fallback hand bone axes (the Adventurer rig, which has no finger bones): local +Y runs along the fingers, local -Z is the palm normal.
        // A rig with finger bones (the Canopy Scout) has its own axes; they are measured from the bones in MeasureAxes (JAM-018).
        static readonly Vector3 FingerAxis = Vector3.up;
        static readonly Vector3 PalmAxis = Vector3.back;

        // Read-only evidence for tests and tools.
        public float Weight { get; private set; }
        public Vector3 LeftTarget => hands[0].current;
        public Vector3 RightTarget => hands[1].current;
        public bool ApplyIK { get => applyIK; set => applyIK = value; }
        public Quaternion LeftOffset => hands[0].restOffset;
        public Quaternion RightOffset => hands[1].restOffset;


        sealed class Hand
        {
            public AvatarIKGoal goal;
            public HumanBodyBones bone;
            public float side; // -1 left, +1 right (of the player's facing)
            public bool init, stepping;
            public Vector3 planted, from, to, current;
            public float t;
            public Quaternion restOffset;
            public Vector3 fingerLocal = FingerAxis, palmLocal = PalmAxis; // hand-bone-local direction along the fingers / out of the palm
        }

        // Measured on the Adventurer rig (standing idle); replaced by the live measurement as soon as the player stands still.
        readonly Hand[] hands =
        {
            new Hand { goal = AvatarIKGoal.LeftHand, bone = HumanBodyBones.LeftHand, side = -1f, restOffset = Quaternion.Euler(274.36f, 283.31f, 260.12f) },
            new Hand { goal = AvatarIKGoal.RightHand, bone = HumanBodyBones.RightHand, side = 1f, restOffset = Quaternion.Euler(274.32f, 72.80f, 103.78f) },
        };
        sealed class FingerJoint { public HumanBodyBones bone; public Quaternion deltaLocal; } // newLocal = currentLocal * deltaLocal at full straightening
        readonly System.Collections.Generic.List<FingerJoint> fingerJoints = new System.Collections.Generic.List<FingerJoint>(30);
        PlayerController controller;
        Animator animator;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake() => animator = GetComponent<Animator>();

        void OnEnable()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (ledgeClimb == null) ledgeClimb = GetComponentInParent<PlayerLedgeClimb>();
            controller = GetComponentInParent<PlayerController>();
            if (animator == null || !animator.isHuman || ledgeClimb == null)
            {
                Debug.LogWarning($"{nameof(PlayerHandIK)} on '{name}' disabled: needs a Humanoid Animator and a PlayerLedgeClimb on a parent.", this);
                enabled = false;
                return;
            }
            foreach (var h in hands) MeasureAxes(h);
            MeasureFingers();
            Reset();
        }

        // For every finger chain (hand > proximal > intermediate > distal) find the local rotation of each joint that makes the chain continue in a straight line,
        // measured on the pose the rig has when enabled (its rest pose; the clips carry no finger curves). The transforms are restored afterwards.
        void MeasureFingers()
        {
            fingerJoints.Clear();
            for (int side = 0; side < 2; side++)
            {
                Transform hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var first = side == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
                if (hand == null) continue;
                for (int finger = 0; finger < 5; finger++)
                {
                    var bones = new HumanBodyBones[3]; var tr = new Transform[3]; bool ok = true;
                    for (int j = 0; j < 3; j++) { bones[j] = first + finger * 3 + j; tr[j] = animator.GetBoneTransform(bones[j]); if (tr[j] == null) ok = false; }
                    if (!ok) continue;
                    var rest = new Quaternion[3]; for (int j = 0; j < 3; j++) rest[j] = tr[j].localRotation;
                    var delta = new Quaternion[3];
                    Transform parent = hand;
                    for (int j = 0; j < 3; j++)
                    {
                        Transform child = j < 2 ? tr[j + 1] : (tr[j].childCount > 0 ? tr[j].GetChild(0) : null);
                        if (child != null)
                        {
                            Vector3 want = (tr[j].position - parent.position).normalized, have = (child.position - tr[j].position).normalized;
                            if (want.sqrMagnitude > 0.5f && have.sqrMagnitude > 0.5f)
                                tr[j].rotation = Quaternion.FromToRotation(have, want) * tr[j].rotation;
                            delta[j] = Quaternion.Inverse(rest[j]) * tr[j].localRotation;
                        }
                        else delta[j] = delta[Mathf.Max(0, j - 1)]; // fingertip without an end bone: bend like the joint above
                        parent = tr[j];
                    }
                    for (int j = 0; j < 3; j++) { tr[j].localRotation = rest[j]; fingerJoints.Add(new FingerJoint { bone = bones[j], deltaLocal = delta[j] }); }
                }
            }
        }

        // Hand bone axes differ between rigs. Fingers run from the hand bone to the middle proximal bone; the palm normal is perpendicular to the fingers and to the
        // index-to-little line, on the side where (fingers forward, palm down) puts the thumb towards the body: out of the palm = -cross(left) / +cross(right).
        // Rigs without finger bones keep the Adventurer defaults.
        void MeasureAxes(Hand h)
        {
            h.fingerLocal = FingerAxis; h.palmLocal = PalmAxis;
            bool left = h.side < 0f;
            Transform hand = animator.GetBoneTransform(h.bone);
            Transform mid = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Transform idx = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform lit = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (hand == null || mid == null || idx == null || lit == null) return;
            Vector3 finger = (mid.position - hand.position).normalized;
            Vector3 cross = Vector3.Cross(finger, idx.position - lit.position);
            if (finger.sqrMagnitude < 0.5f || cross.sqrMagnitude < 1e-8f) return;
            Vector3 palm = left ? -cross.normalized : cross.normalized;
            h.fingerLocal = hand.InverseTransformDirection(finger).normalized;
            h.palmLocal = hand.InverseTransformDirection(palm).normalized;
        }

        void OnDisable() => Reset();

        void Reset()
        {
            Weight = 0f;
            foreach (var h in hands) { h.init = false; h.stepping = false; }
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || animator == null || ledgeClimb == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // The Humanoid IK goal rotation is the bone rotation times a fixed per-rig offset. Re-measure it whenever the pose is static
            // (standing still on the ground, IK off), where the bone and the animated goal agree.
            if (Weight <= 0f && controller != null && controller.IsGrounded && controller.Speed < 0.05f)
                foreach (var h in hands)
                {
                    Transform bn = animator.GetBoneTransform(h.bone);
                    if (bn != null) h.restOffset = Quaternion.Inverse(bn.rotation) * animator.GetIKRotation(h.goal);
                }
            float target = applyIK ? ledgeClimb.HandTargetWeight : 0f;
            float rate = target > Weight ? 1f / blendInTime : 1f / blendOutTime;
            Weight = Mathf.MoveTowards(Weight, target, rate * dt);
            if (Weight <= 0.001f && target <= 0f)
            {
                Weight = 0f;
                foreach (var h in hands)
                {
                    h.init = false; h.stepping = false;
                    animator.SetIKPositionWeight(h.goal, 0f); animator.SetIKRotationWeight(h.goal, 0f);
                }
                return;
            }

            ledgeClimb.GetHandFrame(out Vector3 edge, out Vector3 normal, out bool turning);
            Quaternion worldBasis = Quaternion.LookRotation(-normal, Vector3.down); // fingers across the ledge top (away from the player), palm down

            foreach (var h in hands)
            {
                Vector3 ideal = IdealTarget(h, edge, normal);
                if (!h.init || turning) { h.planted = ideal; h.stepping = false; h.init = true; }
                else if (!h.stepping)
                {
                    float d = (ideal - h.planted).magnitude;
                    bool otherBusy = h == hands[0] ? hands[1].stepping : hands[0].stepping;
                    if (d > stepDistance * 3f || (d > stepDistance && !otherBusy))
                    {
                        Vector3 lead = (ideal - h.planted).normalized * stepLead;
                        h.from = h.planted;
                        h.to = SnapToSurface(ideal + new Vector3(lead.x, 0f, lead.z), ideal);
                        h.t = 0f;
                        h.stepping = true;
                    }
                }
                if (h.stepping)
                {
                    h.t += dt / stepTime;
                    float k = Mathf.Clamp01(h.t);
                    float e = k * k * (3f - 2f * k);
                    Vector3 p = Vector3.Lerp(h.from, h.to, e);
                    p.y += Mathf.Sin(k * Mathf.PI) * stepLift;
                    h.current = p;
                    if (h.t >= 1f) { h.stepping = false; h.planted = h.to; h.current = h.to; }
                }
                else h.current = h.planted;

                animator.SetIKPositionWeight(h.goal, Weight);
                animator.SetIKPosition(h.goal, h.current);
                animator.SetIKRotationWeight(h.goal, Weight * rotationWeight);
                Quaternion boneTarget = worldBasis * Quaternion.Inverse(Quaternion.LookRotation(h.fingerLocal, h.palmLocal)); // bone rotation that maps the finger/palm axes onto it
                animator.SetIKRotation(h.goal, boneTarget * h.restOffset);
            }

            if (straightenFingers > 0f)
                foreach (var f in fingerJoints)
                {
                    Transform t = animator.GetBoneTransform(f.bone);
                    if (t == null) continue;
                    animator.SetBoneLocalRotation(f.bone, Quaternion.Slerp(t.localRotation, t.localRotation * f.deltaLocal, Weight * straightenFingers));
                }
        }

        // Where the hand should rest: shoulder width apart along the ledge, inset from the lip, on the actual top surface.
        // If that spot is off the end of the ledge, the offset shrinks until it is on the top.
        Vector3 IdealTarget(Hand h, Vector3 edge, Vector3 normal)
        {
            Vector3 r = Vector3.Cross(Vector3.up, -normal);
            Vector3 fallback = new Vector3(edge.x, edge.y, edge.z) - normal * insetFromLip;
            for (int i = 0; i < 4; i++)
            {
                float lat = h.side * shoulderHalfWidth * (1f - i / 3f);
                Vector3 xz = edge + r * lat - normal * insetFromLip;
                if (!SurfaceAt(xz, edge.y, out float y)) continue;
                if (i < 3 && !SurfaceAt(xz + r * Mathf.Sign(lat) * 0.05f, edge.y, out _)) continue; // keep a margin from the ledge end
                return new Vector3(xz.x, y + wristAboveSurface, xz.z);
            }
            return new Vector3(fallback.x, edge.y + wristAboveSurface, fallback.z);
        }

        Vector3 SnapToSurface(Vector3 p, Vector3 fallback)
        {
            if (SurfaceAt(p, fallback.y - wristAboveSurface, out float y)) return new Vector3(p.x, y + wristAboveSurface, p.z);
            return fallback;
        }

        bool SurfaceAt(Vector3 xz, float refY, out float y)
        {
            y = 0f;
            // JAM-053: a rock lip is bumpy, so look a little higher and deeper for the surface under each hand and accept any walkable slope (>= 0.6), not just a flat top.
            int count = Physics.RaycastNonAlloc(new Vector3(xz.x, refY + 0.45f, xz.z), Vector3.down, hits, 0.95f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(ledgeClimb.transform)) continue;
                if (hit.normal.y < 0.6f || hit.distance >= best) continue;
                best = hit.distance; y = hit.point.y; found = true;
            }
            return found;
        }
    }
}
