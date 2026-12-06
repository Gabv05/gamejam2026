using UnityEngine;

namespace GameJam
{
    /// <summary>Tunables the pendulum maths needs (copied from <see cref="RopeSwingConfig"/>, so the maths has no asset dependency).</summary>
    public struct RopeSwingParams
    {
        /// <summary>Gravity magnitude, m/s^2 (positive).</summary>
        public float gravity;
        /// <summary>Tangential pump acceleration, m/s^2.</summary>
        public float pumpAccel;
        /// <summary>Exponential angular drag, 1/s.</summary>
        public float airDamping;
        /// <summary>Largest swing angle from straight down, degrees.</summary>
        public float maxSwingAngleDeg;
        /// <summary>Largest angular speed, rad/s.</summary>
        public float maxAngularSpeed;
        /// <summary>
        /// Rate (1/s) at which swing motion outside the swing plane (JAM-036) dies away: sideways angular velocity and sideways bob offset
        /// decay as exp(-rate t). 0 turns the planar constraint off (free spherical pendulum, used by the old tests).
        /// </summary>
        public float planeDamping;

        public static RopeSwingParams Default => new RopeSwingParams
        {
            gravity = 15.4f, pumpAccel = 5f, airDamping = 0.04f, maxSwingAngleDeg = 75f, maxAngularSpeed = 3f, planeDamping = 10f
        };
    }

    /// <summary>
    /// The "body gyro": a momentum accumulator for the rope swing (JAM-021). It is the single owner of swing state: the bob direction
    /// (unit vector from the anchor to the grip) and the angular velocity vector about the anchor. It is not a physics body; the player
    /// is moved from it through CharacterController.Move so collisions stay consistent.
    /// Pure maths on <see cref="Vector3"/> values, no Unity object dependencies, so it is unit-tested in EditMode.
    /// Model: spherical pendulum of constant length L (gravity torque, pump along the motion, small damping, angle and speed caps).
    /// Per unit mass: E = 0.5 L^2 |w|^2 + g L d.y, d.y = -cos(angle). Integration is leapfrog in fixed substeps (energy stays bounded).
    /// </summary>
    public sealed class RopeMomentum
    {
        const float MaxSubstep = 1f / 120f;
        const float PumpSoftZoneDeg = 10f;

        public RopeSwingParams Params = RopeSwingParams.Default;

        /// <summary>Unit vector from the anchor to the grip.</summary>
        public Vector3 BobDirection { get; private set; } = Vector3.down;
        /// <summary>Angular velocity about the anchor (rad/s). Always perpendicular to the bob direction.</summary>
        public Vector3 AngularVelocity { get; private set; }
        /// <summary>Anchor-to-grip distance (m), fixed while attached.</summary>
        public float Length { get; private set; }
        public bool IsAttached { get; private set; }
        /// <summary>Horizontal unit direction the swing plane runs along (the plane holds this and straight up). Zero when detached.</summary>
        public Vector3 PlaneForward { get; private set; }
        /// <summary>Horizontal unit normal of the swing plane.</summary>
        public Vector3 PlaneNormal { get; private set; }
        /// <summary>How far the bob is out of the swing plane, degrees (0 = planar swing).</summary>
        public float OutOfPlaneDeg => IsAttached && PlaneNormal.sqrMagnitude > 0.5f ? Mathf.Asin(Mathf.Clamp(Mathf.Abs(Vector3.Dot(BobDirection, PlaneNormal)), 0f, 1f)) * Mathf.Rad2Deg : 0f;

        /// <summary>Grip position relative to the anchor.</summary>
        public Vector3 BobOffset => BobDirection * Length;
        /// <summary>Linear velocity of the grip: w x r.</summary>
        public Vector3 TangentVelocity => Vector3.Cross(AngularVelocity, BobOffset);
        /// <summary>Angle between the rope and straight down, degrees.</summary>
        public float SwingAngleDeg => Vector3.Angle(Vector3.down, BobDirection);
        /// <summary>Mechanical energy per unit mass (zero potential at the anchor height).</summary>
        public float Energy => 0.5f * Length * Length * AngularVelocity.sqrMagnitude + Params.gravity * Length * BobDirection.y;
        /// <summary>Largest angle (degrees) the current energy reaches (the turning point). 180 when the energy goes over the top.</summary>
        public float AmplitudeDeg
        {
            get
            {
                if (!IsAttached || Params.gravity <= 0f || Length <= 0f) return 0f;
                float c = -Energy / (Params.gravity * Length); // cos(angle at the turning point)
                return Mathf.Acos(Mathf.Clamp(c, -1f, 1f)) * Mathf.Rad2Deg;
            }
        }
        /// <summary>Fastest tangent speed the caps allow (m/s): bottom of the largest allowed swing, or the angular-speed cap.</summary>
        public float MaxTangentSpeed
        {
            get
            {
                if (Length <= 0f) return 0f;
                float cap = Mathf.Clamp(Params.maxSwingAngleDeg, 1f, 179f) * Mathf.Deg2Rad;
                float energyLimited = Mathf.Sqrt(Mathf.Max(0f, 2f * Params.gravity * Length * (1f - Mathf.Cos(cap))));
                return Mathf.Min(energyLimited, Params.maxAngularSpeed * Length);
            }
        }

        /// <summary>
        /// Starts a swing from a grip at <paramref name="offsetFromAnchor"/> moving at <paramref name="linearVelocity"/>.
        /// The angular velocity is w = r x v / |r|^2 (the radial part of the velocity is lost to the rope), then capped.
        /// </summary>
        public void Attach(Vector3 linearVelocity, Vector3 offsetFromAnchor) => Attach(linearVelocity, offsetFromAnchor, Vector3.zero);

        /// <summary>
        /// As <see cref="Attach(Vector3, Vector3)"/>, and fixes the swing plane (JAM-036): vertical plus the horizontal approach direction.
        /// With almost no horizontal approach speed it uses the bob's own horizontal direction when swung out, else
        /// <paramref name="fallbackForward"/> (the player's facing), else world forward.
        /// </summary>
        public void Attach(Vector3 linearVelocity, Vector3 offsetFromAnchor, Vector3 fallbackForward)
        {
            float length = offsetFromAnchor.magnitude;
            if (length < 0.01f)
            {
                offsetFromAnchor = Vector3.down * 0.01f;
                length = 0.01f;
            }
            Length = length;
            BobDirection = offsetFromAnchor / length;
            AngularVelocity = Vector3.Cross(offsetFromAnchor, linearVelocity) / (length * length);
            IsAttached = true;
            SetPlaneForward(PickPlaneForward(linearVelocity, fallbackForward));
            ApplyCaps();
        }

        const float PlaneMinApproachSpeed = 0.5f;

        Vector3 PickPlaneForward(Vector3 linearVelocity, Vector3 fallbackForward)
        {
            Vector3 v = new Vector3(linearVelocity.x, 0f, linearVelocity.z);
            if (v.magnitude > PlaneMinApproachSpeed) return v.normalized;
            Vector3 b = new Vector3(BobDirection.x, 0f, BobDirection.z);
            if (b.magnitude > 0.08f) return b.normalized;
            Vector3 f = new Vector3(fallbackForward.x, 0f, fallbackForward.z);
            if (f.sqrMagnitude > 1e-6f) return f.normalized;
            return Vector3.forward;
        }

        void SetPlaneForward(Vector3 forward)
        {
            PlaneForward = forward;
            PlaneNormal = Vector3.Cross(Vector3.up, forward).normalized;
        }

        /// <summary>Turns the whole swing (plane, bob and angular velocity) about the vertical, so the player can steer toward the next rope.</summary>
        public void SteerPlane(float degrees)
        {
            if (!IsAttached || Mathf.Abs(degrees) < 1e-6f) return;
            Quaternion q = Quaternion.AngleAxis(degrees, Vector3.up);
            BobDirection = (q * BobDirection).normalized;
            AngularVelocity = q * AngularVelocity;
            SetPlaneForward(q * PlaneForward);
        }

        /// <summary>
        /// Advances the swing by <paramref name="dt"/> seconds. <paramref name="pumpInput"/> (0..1) scales a tangential push
        /// along <paramref name="tangentDir"/> (its component perpendicular to the rope is used). The push fades out as the
        /// amplitude nears the cap, so it never overshoots it.
        /// </summary>
        public void Step(float dt, float pumpInput, Vector3 tangentDir)
        {
            if (!IsAttached || dt <= 0f) return;

            Vector3 push = Vector3.ProjectOnPlane(tangentDir, BobDirection);
            float planeScale = 1f;
            if (Params.planeDamping > 0f && PlaneNormal.sqrMagnitude > 0.5f && push.sqrMagnitude > 1e-6f)
            {
                // Pump acts only along the swing plane: the sideways part of the push is thrown away (and weakens the push).
                Vector3 inPlane = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(push, PlaneNormal), BobDirection);
                planeScale = Mathf.Clamp01(inPlane.magnitude / push.magnitude);
                push = inPlane;
            }
            float pumpAccel = 0f;
            if (push.sqrMagnitude > 1e-6f && pumpInput > 0f)
            {
                push.Normalize();
                float cap = Params.maxSwingAngleDeg;
                float zone = Mathf.Min(PumpSoftZoneDeg, cap * 0.5f);
                float gate = Mathf.Clamp01((cap - AmplitudeDeg) / Mathf.Max(zone, 0.01f));
                pumpAccel = Params.pumpAccel * Mathf.Clamp01(pumpInput) * gate * planeScale;
            }
            Vector3 pushAccel = push * pumpAccel;

            int n = Mathf.Max(1, Mathf.CeilToInt(dt / MaxSubstep));
            float h = dt / n;
            Vector3 d = BobDirection;
            Vector3 w = AngularVelocity;
            bool planar = Params.planeDamping > 0f && PlaneNormal.sqrMagnitude > 0.5f;
            float keep = planar ? Mathf.Exp(-Params.planeDamping * h) : 1f;
            for (int i = 0; i < n; i++)
            {
                w += AngularAcceleration(d, pushAccel) * (0.5f * h);
                float mag = w.magnitude * h;
                if (mag > 1e-9f) d = (Quaternion.AngleAxis(mag * Mathf.Rad2Deg, w.normalized) * d).normalized;
                pushAccel = Vector3.ProjectOnPlane(pushAccel, d);
                w += AngularAcceleration(d, pushAccel) * (0.5f * h);
                if (planar)
                {
                    // Planar swing (JAM-036): the angular velocity of an in-plane swing is along the plane normal. Whatever leaves that axis
                    // (sideways attach velocity, off-plane catches) and any bob offset from the plane decays instead of orbiting.
                    Vector3 pn = PlaneNormal;
                    float wn = Vector3.Dot(w, pn);
                    w = pn * wn + (w - pn * wn) * keep;
                    float dn = Vector3.Dot(d, pn);
                    if (Mathf.Abs(dn) > 1e-7f)
                    {
                        d = (d - pn * (dn * (1f - keep))).normalized;
                        w = Vector3.ProjectOnPlane(w, d);
                    }
                }
            }
            if (Params.airDamping > 0f) w *= Mathf.Exp(-Params.airDamping * dt);

            BobDirection = d;
            AngularVelocity = w;
            ApplyCaps();
        }

        /// <summary>Launch velocity of the grip right now (w x r), before any boost.</summary>
        public Vector3 ReleaseVelocity() => TangentVelocity;

        /// <summary>Detached, at rest: zero momentum.</summary>
        public void Reset()
        {
            BobDirection = Vector3.down;
            AngularVelocity = Vector3.zero;
            Length = 0f;
            IsAttached = false;
            PlaneForward = Vector3.zero;
            PlaneNormal = Vector3.zero;
        }

        /// <summary>
        /// Climbing (JAM-059): changes the anchor-to-grip distance. Angular momentum about the anchor (r^2 * w) is conserved, so shortening the
        /// pendulum spins it faster and lengthening it slows it; the energy caps then apply at the new length. No-op when detached.
        /// </summary>
        public void SetLength(float newLength)
        {
            if (!IsAttached) return;
            newLength = Mathf.Max(0.05f, newLength);
            if (Mathf.Abs(newLength - Length) < 1e-6f) return;
            float k = (Length * Length) / (newLength * newLength);
            Length = newLength;
            AngularVelocity *= k;
            ApplyCaps();
        }

        /// <summary>Extra exponential drag on the angular velocity, 1/s (the S brake, climbing damping).</summary>
        public void Brake(float dt, float rate)
        {
            if (!IsAttached || rate <= 0f || dt <= 0f) return;
            AngularVelocity *= Mathf.Exp(-rate * dt);
        }

        /// <summary>
        /// Aimed swing (JAM-059): turns the swing plane about the vertical toward <paramref name="targetForward"/> (horizontal, either sense of the plane line
        /// counts: it takes whichever is nearer so the plane never turns more than 90 degrees), by at most <paramref name="maxDegrees"/>. Returns the degrees turned.
        /// </summary>
        public float TurnPlaneToward(Vector3 targetForward, float maxDegrees)
        {
            if (!IsAttached || maxDegrees <= 0f) return 0f;
            Vector3 t = new Vector3(targetForward.x, 0f, targetForward.z);
            if (t.sqrMagnitude < 1e-6f || PlaneForward.sqrMagnitude < 0.5f) return 0f;
            t.Normalize();
            if (Vector3.Dot(t, PlaneForward) < 0f) t = -t;
            float angle = Vector3.SignedAngle(PlaneForward, t, Vector3.up);
            float step = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            if (Mathf.Abs(step) < 1e-4f) return 0f;
            SteerPlane(step);
            return step;
        }

        /// <summary>Re-seats the bob after a collision moved the body: new direction, angular velocity kept perpendicular to it.</summary>
        public void SetBobDirection(Vector3 direction)
        {
            if (!IsAttached || direction.sqrMagnitude < 1e-8f) return;
            BobDirection = direction.normalized;
            AngularVelocity = Vector3.ProjectOnPlane(AngularVelocity, BobDirection);
        }

        /// <summary>Scales the angular velocity (wall and ceiling contact).</summary>
        public void ScaleAngular(float factor)
        {
            AngularVelocity *= Mathf.Max(0f, factor);
        }

        Vector3 AngularAcceleration(Vector3 d, Vector3 tangentAccel)
        {
            // alpha = (r x a) / L^2 = (d x a) / L, with a = gravity + pump.
            Vector3 a = Vector3.down * Params.gravity + tangentAccel;
            return Vector3.Cross(d, a) / Length;
        }

        void ApplyCaps()
        {
            Vector3 d = BobDirection;
            Vector3 w = Vector3.ProjectOnPlane(AngularVelocity, d); // drop any spin about the rope
            float cap = Mathf.Clamp(Params.maxSwingAngleDeg, 1f, 179f);

            // Position beyond the largest angle: seat it on the cone and drop the motion.
            float angle = Vector3.Angle(Vector3.down, d);
            if (angle > cap)
            {
                Vector3 axis = Vector3.Cross(Vector3.down, d);
                if (axis.sqrMagnitude < 1e-8f) axis = Vector3.right;
                d = (Quaternion.AngleAxis(cap, axis.normalized) * Vector3.down).normalized;
                w = Vector3.zero;
            }
            else if (Params.gravity > 0f)
            {
                // Kinetic energy allowed at this height so the turning angle stays within the cap.
                float eCap = -Params.gravity * Length * Mathf.Cos(cap * Mathf.Deg2Rad);
                float potential = Params.gravity * Length * d.y;
                float ke = 0.5f * Length * Length * w.sqrMagnitude;
                float allowed = Mathf.Max(0f, eCap - potential);
                if (ke > allowed && ke > 1e-9f) w *= Mathf.Sqrt(allowed / ke);
            }
            float maxW = Params.maxAngularSpeed;
            if (maxW > 0f && w.magnitude > maxW) w = w.normalized * maxW;

            BobDirection = d;
            AngularVelocity = w;
        }
    }
}
