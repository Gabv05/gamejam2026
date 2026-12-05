using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Running vault over a low obstacle. When the player is grounded and runs (horizontal speed at or above minRunSpeed) toward an obstacle with a flat,
    /// walkable top between minHeight and maxHeight above the ground, no deeper than maxDepth and no thinner than minDepth, with a clear approach, headroom
    /// and a free landing spot beyond it, the Vault clip plays and its root motion carries the body over. Jumping near such an obstacle while running vaults too;
    /// a standing jump (below minRunSpeed) stays a normal jump, and anything higher than maxHeight is left to the ledge grab when airborne.
    /// The clip's forward root motion (clipRootMotionZ, 2.46 m authored) is scaled by a distance scale of 1..1.7 that grows with running speed, and the clip is
    /// played at a speed chosen so the average speed on the obstacle equals the entry speed (no fast-forward look, no lost momentum).
    /// During the vault the CharacterController ignores the obstacle's own collider only; the end position is reconciled to the validated landing point;
    /// a timeout, disable, destroy and Teleport always restore normal movement.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)] // after PlayerController.Update
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerVault : MonoBehaviour
    {
        [Header("Trigger")]
        [Tooltip("Horizontal speed at or above which a vault can start (m/s).")]
        [SerializeField, Min(0.5f)] float minRunSpeed = 3.0f;
        [Tooltip("Obstacle top height above the ground, lowest to highest (m).")]
        [SerializeField, Min(0.1f)] float minHeight = 0.6f;
        [SerializeField, Min(0.1f)] float maxHeight = 1.1f;
        [Tooltip("Obstacle depth (along the run direction) the vault accepts (m). Shallower is stepped or jumped over, deeper is refused.")]
        [SerializeField, Min(0f)] float minDepth = 0.15f;
        [SerializeField, Min(0.1f)] float maxDepth = 0.8f;
        [Tooltip("Largest angle between the run direction and the obstacle face's inward normal (degrees).")]
        [SerializeField, Range(1f, 89f)] float maxApproachAngle = 35f;
        [Tooltip("Free space needed beyond the obstacle at the landing spot: capsule radius and height (m).")]
        [SerializeField, Min(0.1f)] float landingRadius = 0.36f;
        [SerializeField, Min(0.5f)] float landingHeight = 1.8f;
        [Tooltip("Minimum clear distance between the obstacle's back edge and the landing spot (m).")]
        [SerializeField, Min(0f)] float landingMargin = 0.25f;
        [SerializeField] LayerMask probeLayers = ~0;

        [Header("Clip match (Adventurer_Vault)")]
        [Tooltip("Forward root motion of the Vault clip as imported (m).")]
        [SerializeField, Min(0.5f)] float clipRootMotionZ = 2.46f;
        [Tooltip("Clip root travel when the left hand reaches the obstacle top (frame 6), and how far the hand reaches in front of the root.")]
        [SerializeField, Min(0f)] float handContactRootZ = 0.86f;
        [SerializeField, Min(0f)] float handReach = 0.5f;
        [Tooltip("Obstacle top height the Vault clip was authored against (m). The clip's vertical root motion is scaled by obstacleHeight / this, within the clamp below, so the hand lands on the top and the legs clear it at other heights.")]
        [SerializeField, Min(0.1f)] float authoredObstacleHeight = 0.9f;
        [SerializeField] Vector2 heightScaleClamp = new Vector2(0.8f, 1.3f);
        [Tooltip("Distance scale at minRunSpeed and at sprint speed. Scales the clip's forward root motion.")]
        [SerializeField] Vector2 distanceScaleRange = new Vector2(1.0f, 1.7f);
        [Tooltip("Speed at which the distance scale reaches its maximum.")]
        [SerializeField, Min(0.5f)] float fullScaleSpeed = 7f;
        [Tooltip("Largest speed multiplier on the Vault animation.")]
        [SerializeField, Range(0.5f, 2.5f)] float maxAnimSpeed = 1.6f;
        [Tooltip("Distance tolerance when waiting for the trigger distance (m). Covers one frame of travel at sprint speed.")]
        [SerializeField, Min(0.01f)] float triggerTolerance = 0.18f;
        [SerializeField, Min(0f)] float cooldownAfterVault = 0.3f;
        [Tooltip("Safety: the vault is forced to finish this long after its planned end.")]
        [SerializeField, Min(0.1f)] float timeoutMargin = 0.75f;
        [SerializeField, Min(0f)] float endGrace = 0.05f;

        // Read-only evidence for tests and tools.
        public bool IsVaulting { get; private set; }
        public string LastRefuseReason { get; private set; } = "";
        public float LastObstacleHeight { get; private set; }
        public float LastObstacleDepth { get; private set; }
        public float LastEntrySpeed { get; private set; }
        public float LastExitSpeed { get; private set; }
        public float LastDistanceScale { get; private set; }
        public float LastAnimSpeed { get; private set; }
        public float LastLandingError { get; private set; } = -1f;
        public Vector3 LastLandingOffset { get; private set; }
        public Vector3 LastRootMotion { get; private set; }
        public int VaultCount { get; private set; }

        PlayerController controller;
        CharacterController body;
        bool subscribed;
        bool jumpedThisFrame;
        float cooldown;
        float elapsed, planned;
        Vector3 dir, startPos, landing;
        float entrySpeed;
        Collider ignored;
        float prevGroundedFrameSpeed;

        static readonly RaycastHit[] hits = new RaycastHit[10];
        static readonly Collider[] overlaps = new Collider[12];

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
                Debug.LogWarning($"{nameof(PlayerVault)} on '{name}' needs PlayerController and CharacterController; disabled.", this);
                enabled = false;
                return;
            }
            controller.Jumped += OnJumped;
            controller.Teleported += OnTeleported;
            subscribed = true;
            IsVaulting = false;
            cooldown = 0f;
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup();

        void Cleanup()
        {
            if (subscribed && controller != null)
            {
                controller.Jumped -= OnJumped;
                controller.Teleported -= OnTeleported;
            }
            subscribed = false;
            if (IsVaulting && controller != null && controller.IsVaulting)
            {
                SetIgnore(false);
                controller.EndExternalControl(false, Vector3.zero);
                controller.RaiseVaultEnded();
            }
            SetIgnore(false);
            IsVaulting = false;
        }

        void OnJumped() => jumpedThisFrame = true;

        void OnTeleported(Vector3 delta)
        {
            SetIgnore(false);
            IsVaulting = false;
            cooldown = cooldownAfterVault;
        }

        void SetIgnore(bool ignore)
        {
            if (ignored == null || body == null) { if (!ignore) ignored = null; return; }
            Physics.IgnoreCollision(body, ignored, ignore);
            if (!ignore) ignored = null;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            if (IsVaulting)
            {
                if (!controller.IsVaulting)
                {
                    // Someone else ended external control under us (Teleport, disable and enable).
                    SetIgnore(false);
                    IsVaulting = false;
                }
                else { TickVault(dt); return; }
            }

            cooldown -= dt;
            bool jumped = jumpedThisFrame;
            jumpedThisFrame = false;

            if (cooldown > 0f) { prevGroundedFrameSpeed = controller.Speed; return; }
            bool groundedOrJustJumped = controller.IsGrounded || (jumped && controller.Mode == PlayerControlMode.Normal);
            if (controller.Mode != PlayerControlMode.Normal || !groundedOrJustJumped) return;

            Vector3 horizontal = controller.HorizontalVelocity;
            float speed = horizontal.magnitude;
            // On the jump frame the controller already moved us up; use last frame's running speed as the entry speed.
            if (jumped) speed = Mathf.Max(speed, prevGroundedFrameSpeed);
            prevGroundedFrameSpeed = speed;
            if (speed < minRunSpeed) return;

            Vector3 d = horizontal.sqrMagnitude > 0.25f ? horizontal.normalized : transform.forward;
            if (TryFindVault(d, speed, jumped, out Plan plan, out string reason))
                Begin(plan);
            else
                LastRefuseReason = reason;
        }

        struct Plan
        {
            public Vector3 dir, landing;
            public float height, depth, scale, animSpeed, entry;
            public Collider obstacle;
        }

        /// <summary>Evaluates the vault rule from the player's current position for a run direction and speed. For tests and tools.</summary>
        public bool Evaluate(Vector3 position, Vector3 runDirection, float speed, out string reason) =>
            TryFindVault(position, runDirection, speed, true, out _, out reason);

        bool TryFindVault(Vector3 d, float speed, bool jumped, out Plan plan, out string reason) =>
            TryFindVault(transform.position, d, speed, jumped, out plan, out reason);

        bool TryFindVault(Vector3 pos, Vector3 d, float speed, bool anyDistance, out Plan plan, out string reason)
        {
            plan = default;
            d = Vector3.ProjectOnPlane(d, Vector3.up).normalized;
            if (d.sqrMagnitude < 0.5f) { reason = "no direction"; return false; }

            // Ground under the player.
            float groundY = pos.y;
            if (Raycast(pos + Vector3.up * 0.5f, Vector3.down, 1.0f, out RaycastHit g)) groundY = g.point.y;

            float t = Mathf.Clamp01((speed - minRunSpeed) / Mathf.Max(0.1f, fullScaleSpeed - minRunSpeed));
            float scale = Mathf.Lerp(distanceScaleRange.x, distanceScaleRange.y, t);
            float triggerDistance = handContactRootZ * scale + handReach;
            float probeLength = triggerDistance + triggerTolerance;

            // 1. Obstacle face in front, at knee height.
            if (!Raycast(new Vector3(pos.x, groundY + 0.3f, pos.z), d, probeLength + 0.5f, out RaycastHit face))
            { reason = "nothing ahead"; return false; }
            if (Mathf.Abs(face.normal.y) > 0.3f) { reason = "not a vertical face"; return false; }
            Vector3 n = new Vector3(face.normal.x, 0f, face.normal.z).normalized;
            if (Vector3.Angle(d, -n) > maxApproachAngle) { reason = "approach angle"; return false; }
            float dist = face.distance;
            if (!anyDistance && dist > probeLength) { reason = "too far"; return false; }
            if (dist > probeLength) { reason = "too far"; return false; }

            // 2. Flat walkable top within the height band.
            Vector3 topStart = face.point + d * 0.06f;
            topStart.y = groundY + maxHeight + 0.4f;
            if (!Raycast(topStart, Vector3.down, maxHeight + 0.4f + 0.5f, out RaycastHit top))
            { reason = "no top"; return false; }
            float h = top.point.y - groundY;
            if (top.normal.y < 0.9f) { reason = "top not flat"; return false; }
            if (h < minHeight) { reason = $"too low (h={h:F2})"; return false; }
            if (h > maxHeight) { reason = $"too high (h={h:F2})"; return false; }

            // 3. Clear approach at hip height up to the face, and space above the top for the arc.
            if (Raycast(new Vector3(pos.x, groundY + h + 0.35f, pos.z), d, dist + 0.1f, out _))
            { reason = "approach blocked"; return false; }

            // 4. Depth: walk the top until it ends.
            float depth = 0f;
            bool ended = false;
            for (float s = 0.05f; s <= maxDepth + 0.35f; s += 0.05f)
            {
                Vector3 p = face.point + d * (0.06f + s);
                p.y = top.point.y + 0.3f;
                if (!Raycast(p, Vector3.down, 0.3f + 0.12f, out RaycastHit hh) || Mathf.Abs(hh.point.y - top.point.y) > 0.1f)
                { depth = s - 0.0f; ended = true; break; }
            }
            if (!ended) { reason = $"too deep (> {maxDepth + 0.35f:F2})"; return false; }
            if (depth > maxDepth + 0.04f) { reason = $"too deep (d={depth:F2})"; return false; }
            if (depth < minDepth) { reason = $"too shallow (d={depth:F2})"; return false; }
            if (Raycast(new Vector3(pos.x, groundY + h + 0.5f, pos.z), d, dist + depth + 0.5f, out _))
            { reason = "no clearance above the obstacle"; return false; }

            // 5. Landing spot: flat ground, free capsule, beyond the back edge by the margin.
            float travel = clipRootMotionZ * scale;
            Vector3 land = new Vector3(pos.x, groundY, pos.z) + d * travel;
            if (dist + depth + landingMargin > travel) { reason = "landing too close (obstacle too deep for the run-up)"; return false; }
            if (!Raycast(land + Vector3.up * 0.8f, Vector3.down, 1.6f, out RaycastHit lg) || lg.normal.y < 0.9f || Mathf.Abs(lg.point.y - groundY) > 0.3f)
            { reason = "no flat landing ground"; return false; }
            land.y = lg.point.y;
            float r = landingRadius;
            if (Overlaps(land + Vector3.up * (r + 0.05f), land + Vector3.up * (landingHeight - r), r, face.collider))
            { reason = "landing blocked"; return false; }

            // Animation speed so the average speed over the clip equals the entry speed. clip average = travel / (clipLength / animSpeed).
            float clipLength = controller.VaultClipLength > 0.05f ? controller.VaultClipLength : 0.833f;
            float anim = Mathf.Clamp(speed * clipLength / travel, 0.5f, maxAnimSpeed);

            plan = new Plan { dir = d, landing = land, height = h, depth = depth, scale = scale, animSpeed = anim, entry = speed, obstacle = face.collider };
            reason = "ok";
            return true;
        }

        bool Raycast(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, probeLayers, QueryTriggerInteraction.Ignore);
            best = default;
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
            return found;
        }

        bool Overlaps(Vector3 a, Vector3 b, float radius, Collider ignoreObstacle)
        {
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, overlaps, probeLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = overlaps[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                return true;
            }
            return false;
        }

        // ---- Vault ----------------------------------------------------------------------------

        void Begin(Plan plan)
        {
            if (!controller.BeginExternalControl(PlayerControlMode.Vaulting)) return;
            IsVaulting = true;
            dir = plan.dir;
            landing = plan.landing;
            startPos = transform.position;
            entrySpeed = plan.entry;
            elapsed = 0f;
            float clipLength = controller.VaultClipLength > 0.05f ? controller.VaultClipLength : 0.833f;
            planned = clipLength / plan.animSpeed + endGrace;
            ignored = plan.obstacle;
            SetIgnoreNow();
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            controller.RootMotionScale = new Vector3(1f, Mathf.Clamp(plan.height / authoredObstacleHeight, heightScaleClamp.x, heightScaleClamp.y), plan.scale);
            controller.VaultAnimSpeed = plan.animSpeed;
            controller.SpeedOverride = plan.entry;
            LastObstacleHeight = plan.height;
            LastObstacleDepth = plan.depth;
            LastEntrySpeed = plan.entry;
            LastDistanceScale = plan.scale;
            LastAnimSpeed = plan.animSpeed;
            LastRefuseReason = "ok";
            LastLandingError = -1f;
            controller.RaiseVaultStarted();
        }

        void SetIgnoreNow()
        {
            if (ignored != null) Physics.IgnoreCollision(body, ignored, true);
        }

        void TickVault(float dt)
        {
            elapsed += dt;
            bool rootDriven = controller.VaultClipLength > 0.05f;
            if (rootDriven && !controller.RootMotionReceived && elapsed > 0.3f) rootDriven = false; // animator never delivered root motion

            if (!rootDriven)
            {
                // Procedural fallback: straight line to the landing with a small hop.
                float s = Mathf.Clamp01(elapsed / planned);
                Vector3 flat = Vector3.Lerp(new Vector3(startPos.x, 0f, startPos.z), new Vector3(landing.x, 0f, landing.z), s);
                float y = Mathf.Lerp(startPos.y, landing.y, s) + 0.35f * Mathf.Sin(s * Mathf.PI);
                controller.ExternalMove(new Vector3(flat.x, y, flat.z) - transform.position);
            }

            if (elapsed >= planned || elapsed >= planned + timeoutMargin) Finish();
        }

        void Finish()
        {
            LastRootMotion = controller.RootMotionApplied;
            SetIgnore(false); // collisions back on before the final reconcile and normal movement

            Vector3 residual = landing - transform.position;
            if (residual.sqrMagnitude > 1e-6f) controller.ExternalMove(residual);
            if ((landing - transform.position).sqrMagnitude > 0.03f * 0.03f)
                controller.SnapTo(landing, Quaternion.LookRotation(dir, Vector3.up));
            LastLandingError = (transform.position - landing).magnitude;
            LastLandingOffset = transform.position - startPos;

            // Keep the running speed (grounded: the controller sticks to the floor on the next frame).
            LastExitSpeed = entrySpeed;
            controller.EndExternalControl(true, dir * entrySpeed);
            controller.VaultAnimSpeed = 1f;
            IsVaulting = false;
            cooldown = cooldownAfterVault;
            VaultCount++;
            controller.RaiseVaultEnded();
        }
    }
}
