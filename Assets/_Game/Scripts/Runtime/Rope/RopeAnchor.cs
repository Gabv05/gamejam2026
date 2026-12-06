using UnityEngine;

namespace GameJam
{
    /// <summary>How the top of a climbable rope hands the player over to the ground (JAM-059).</summary>
    public enum RopeTopOutMode
    {
        /// <summary>Probe around the anchor for standing room (prefers the cliff side). No room: she stops below the anchor.</summary>
        Auto,
        /// <summary>Use <see cref="RopeAnchor.TopOutTarget"/> (its position is the standing spot, its forward the facing).</summary>
        Target,
        /// <summary>Never top out; she stops at the minimum distance below the anchor.</summary>
        None
    }

    /// <summary>
    /// A rope in the level (JAM-021): a fixed anchor point, a length and a rest direction straight down. No Rigidbody and no rope physics.
    /// The player catches it when the hands are within the catch radius of the rope line (and inside the grab range); while it is held the
    /// visual follows the swing bob (straight, gently bent away from the motion); after release it eases back to rest.
    /// Per-run state (held, visual direction) lives here; the pendulum itself lives in <see cref="RopeMomentum"/> on the player.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RopeAnchor : MonoBehaviour
    {
        [Header("Geometry")]
        [Tooltip("Where the rope is fixed. Falls back to this transform.")]
        [SerializeField] Transform anchorPoint;
        [Tooltip("Rope length in metres (about 4 to 8).")]
        [SerializeField, Min(0.5f)] float length = 6f;
        [Tooltip("Nearest the hands may be to the anchor when catching, metres (no grabbing the top of the rope).")]
        [SerializeField, Min(0f)] float grabMinDistance = 1.5f;
        [Tooltip("0 = use RopeSwingConfig.catchRadius.")]
        [SerializeField, Min(0f)] float catchRadiusOverride;

        [Tooltip("Optional. Only used to draw the catch radius gizmo at the shared value; the player's own config decides the catch.")]
        [SerializeField] RopeSwingConfig config;

        [Header("Behaviour (JAM-059)")]
        [Tooltip("W/S climb this rope.")]
        [SerializeField] bool climbable = true;
        [Tooltip("The rope can be swung (pumped, released with momentum). Off: it only holds and climbs (a cliff rope that should not pendulum).")]
        [SerializeField] bool swingable = true;
        [Tooltip("Closest the grip can climb to the anchor (m).")]
        [SerializeField, Min(0.3f)] float topStopDistance = 1.1f;
        [SerializeField] RopeTopOutMode topOutMode = RopeTopOutMode.Auto;
        [Tooltip("Mode Target: standing spot (position) and facing (forward) on the ledge.")]
        [SerializeField] Transform topOutTarget;
        [Tooltip("Mode Auto: horizontal direction toward the ledge or cliff top (world space). Zero = look for a wall beside the rope and probe past it, then any direction.")]
        [SerializeField] Vector3 topOutDirection = Vector3.zero;

        [Header("Visual")]
        [Tooltip("Preferred visual: skinned bone chain (verlet). When set and ready it replaces the LineRenderer.")]
        [SerializeField] RopeBendVisual bendVisual;
        [Tooltip("Fallback stiff line, used only when there is no bend visual.")]
        [SerializeField] LineRenderer line;
        [SerializeField, Range(2, 32)] int segments = 12;
        [Tooltip("Sideways bow of the held rope away from its motion, as a fraction of the length at full swing speed.")]
        [SerializeField, Range(0f, 0.3f)] float bend = 0.06f;
        [Tooltip("Seconds for the released rope to settle back to rest.")]
        [SerializeField, Min(0.05f)] float restoreTime = 0.6f;
        [Tooltip("Seconds to ease the visual from rest to the held swing.")]
        [SerializeField, Min(0.01f)] float catchBlendTime = 0.15f;

        public bool Climbable => climbable;
        public bool Swingable => swingable;
        /// <summary>Closest distance from the anchor the grip may climb to.</summary>
        public float TopStopDistance => Mathf.Min(topStopDistance, Mathf.Max(0.3f, length - 0.3f));
        public RopeTopOutMode TopOutMode => topOutMode;
        public Transform TopOutTarget => topOutTarget;
        public Vector3 TopOutDirection => topOutDirection;
        public Vector3 AnchorPosition => (anchorPoint != null ? anchorPoint : transform).position;
        public float Length => length;
        public float GrabMinDistance => Mathf.Min(grabMinDistance, length);
        /// <summary>Straight-down rest position of the rope's free end.</summary>
        public Vector3 RestEnd => AnchorPosition + Vector3.down * length;
        public bool IsHeld { get; private set; }
        /// <summary>Direction the visual currently points (unit, from the anchor).</summary>
        public Vector3 VisualDirection => visualDir;

        Vector3 visualDir = Vector3.down;
        Vector3 heldDir = Vector3.down;
        float heldSpeed01;
        Vector3 heldMotionDir;
        float heldTime;
        Vector3[] points;
        float heldLength = -1f;
        float visualLength = -1f;

        public float CatchRadius(float configRadius) => catchRadiusOverride > 0f ? catchRadiusOverride : configRadius;

        /// <summary>
        /// True when the hands can catch this rope: within <paramref name="radius"/> of the rest line and the distance from the anchor is inside
        /// [grabMinDistance, length], so the pendulum can start exactly at the hands with no snap.
        /// </summary>
        public bool CanCatchAt(Vector3 hands, float radius, out float lateralDistance)
        {
            Vector3 anchor = AnchorPosition;
            Vector3 r = hands - anchor;
            float dist = r.magnitude;
            float depth = -r.y;                                  // how far below the anchor, along the rest line
            float clamped = Mathf.Clamp(depth, GrabMinDistance, length);
            Vector3 onLine = anchor + Vector3.down * clamped;
            lateralDistance = Vector3.Distance(hands, onLine);
            return dist >= GrabMinDistance && dist <= length && depth > 0f && lateralDistance <= radius;
        }

        /// <summary>Called every frame by the player while it holds this rope.</summary>
        public void SetHeld(Vector3 bobDirection, float speed01, Vector3 motionDirection, float drawLength = -1f)
        {
            heldLength = drawLength > 0f ? Mathf.Min(drawLength, length) : length;
            if (!IsHeld) heldTime = 0f;
            IsHeld = true;
            heldDir = bobDirection.sqrMagnitude > 1e-6f ? bobDirection.normalized : Vector3.down;
            heldSpeed01 = Mathf.Clamp01(speed01);
            heldMotionDir = motionDirection;
        }

        /// <summary>The player let go (or was reset): the rope eases back to rest.</summary>
        public void SetReleased()
        {
            IsHeld = false;
            heldSpeed01 = 0f;
        }

        Renderer[] renderers;
        bool hidden;

        /// <summary>Hides or shows the rope's renderers (the top out lets go and the rope would pass through her body).</summary>
        public void SetVisualHidden(bool value)
        {
            if (value == hidden) return;
            hidden = value;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].enabled = !value;
        }

        /// <summary>Immediate reset to rest (restart, teleport, disable).</summary>
        public void ResetToRest()
        {
            SetVisualHidden(false);
            IsHeld = false;
            heldSpeed01 = 0f;
            visualDir = Vector3.down;
            heldDir = Vector3.down;
            visualLength = length;
            if (BendReady) bendVisual.ResetToRest(AnchorPosition, length);
            else UpdateLine();
        }

        void OnEnable()
        {
            visualDir = Vector3.down;
            IsHeld = false;
            visualLength = length;
            if (BendReady) bendVisual.ResetToRest(AnchorPosition, length);
            else UpdateLine();
        }

        void OnDisable() { IsHeld = false; SetVisualHidden(false); }

        bool BendReady => bendVisual != null && bendVisual.IsReady;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (IsHeld)
            {
                heldTime += dt;
                float t = Mathf.Clamp01(heldTime / catchBlendTime);
                t = t * t * (3f - 2f * t); // smoothstep: eased in over the grab, exactly the bob afterwards
                visualDir = Vector3.Slerp(Vector3.down, heldDir, t).normalized;
            }
            else if ((visualDir - Vector3.down).sqrMagnitude > 1e-6f)
            {
                float k = 1f - Mathf.Exp(-3f * dt / restoreTime);
                visualDir = Vector3.Slerp(visualDir, Vector3.down, k).normalized;
            }
            if (visualLength < 0f) visualLength = length;
            float wantLength = IsHeld ? heldLength : length; // held: the rope ends at the hands; released: it grows back to full length
            visualLength = Mathf.MoveTowards(visualLength, wantLength, Mathf.Max(0.01f, length) / (IsHeld ? catchBlendTime : restoreTime) * dt);
            if (BendReady) bendVisual.Tick(dt, AnchorPosition, IsHeld, visualDir, visualLength, length);
            else UpdateLine();
        }

        void UpdateLine()
        {
            if (line == null) return;
            int n = Mathf.Max(2, segments);
            if (points == null || points.Length != n) points = new Vector3[n];
            Vector3 anchor = AnchorPosition;
            Vector3 bow = Vector3.zero;
            if (IsHeld && bend > 0f && heldMotionDir.sqrMagnitude > 1e-6f)
                bow = -Vector3.ProjectOnPlane(heldMotionDir.normalized, visualDir) * (bend * length * heldSpeed01);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                float drawn = visualLength > 0f ? visualLength : length;
                points[i] = anchor + visualDir * (drawn * t) + bow * Mathf.Sin(Mathf.PI * t * (drawn / length));
            }
            line.useWorldSpace = true;
            line.positionCount = n;
            line.SetPositions(points);
        }

        void OnValidate()
        {
            length = Mathf.Max(0.5f, length);
            if (bendVisual == null) bendVisual = GetComponentInChildren<RopeBendVisual>();
            if (line == null) line = GetComponentInChildren<LineRenderer>();
            if (!Application.isPlaying && !BendReady) { visualDir = Vector3.down; UpdateLine(); }
        }

        void OnDrawGizmos()
        {
            Vector3 a = AnchorPosition;
            Gizmos.color = new Color(0.9f, 0.7f, 0.2f);
            Gizmos.DrawWireSphere(a, 0.12f);
            Gizmos.DrawLine(a, RestEnd);
            Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.8f);
            Vector3 top = a + Vector3.down * GrabMinDistance;
            Gizmos.DrawLine(top + Vector3.left * 0.3f, top + Vector3.right * 0.3f);
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);
            float radius = CatchRadius(config != null ? config.catchRadius : 1.2f);
            Gizmos.DrawWireSphere(RestEnd, radius);
            Gizmos.DrawWireSphere(a + Vector3.down * (GrabMinDistance + (length - GrabMinDistance) * 0.5f), radius);
            if (climbable)
            {
                Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
                Gizmos.DrawWireCube(a + Vector3.down * TopStopDistance, new Vector3(0.25f, 0.04f, 0.25f)); // highest the grip climbs
                if (topOutMode == RopeTopOutMode.Target && topOutTarget != null) Gizmos.DrawLine(a, topOutTarget.position);
            }
        }
    }
}
