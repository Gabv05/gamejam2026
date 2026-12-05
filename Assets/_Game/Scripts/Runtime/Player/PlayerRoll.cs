using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Replaces Land with a roll after a long fall. Rule: when <see cref="PlayerController.Landed"/> reports an impact speed in
    /// [config.rollImpactSpeedThreshold, config.rollMaxImpact], the roll starts. No damage is applied.
    /// The roll is driven by the Roll clip's root motion (Animator.deltaPosition forwarded by PlayerAnimatorDriver) when the driver reports a clip,
    /// otherwise by a placeholder forward slide of config.rollFallbackDistance. Input is locked during the roll.
    /// A wall stops the roll (CharacterController collision); losing the floor ends it and the player falls; a timeout and Teleport always restore control.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerRoll : MonoBehaviour
    {
        [Tooltip("The roll ends this long after the clip length so the clip's last frames play.")]
        [SerializeField, Min(0f)] float endGrace = 0.1f;

        public bool IsRolling { get; private set; }
        public float LastRollImpact { get; private set; }
        public Vector3 LastRollDistance { get; private set; }
        public string LastEndReason { get; private set; } = "";
        public float LastLandingSpeed { get; private set; }
        public float LastExitSpeed { get; private set; }
        public Vector3 LastDirection => direction;

        PlayerController controller;
        float elapsed;
        float planned;
        bool useRoot;
        bool fallbackPath;
        float prevS;
        Vector3 direction;
        Vector3 startPosition;
        int blockedFrames;
        bool subscribed;
        float landingSpeed;
        float fallbackDistance;
        float fallbackDuration;

        void Awake() => controller = GetComponent<PlayerController>();

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (controller == null)
            {
                Debug.LogWarning($"{nameof(PlayerRoll)} on '{name}' needs a PlayerController; disabled.", this);
                enabled = false;
                return;
            }
            controller.Landed += OnLanded;
            controller.Teleported += OnTeleported;
            subscribed = true;
            IsRolling = false;
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup();

        void Cleanup()
        {
            if (subscribed && controller != null)
            {
                controller.Landed -= OnLanded;
                controller.Teleported -= OnTeleported;
            }
            subscribed = false;
            IsRolling = false;
        }

        void OnTeleported(Vector3 delta) => IsRolling = false;

        /// <summary>True when an impact of this speed should roll instead of land.</summary>
        public bool ShouldRoll(float impactSpeed)
        {
            var c = controller != null ? controller.Config : null;
            return c != null && impactSpeed >= c.rollImpactSpeedThreshold && impactSpeed <= c.rollMaxImpact;
        }

        void OnLanded(float impactSpeed)
        {
            if (IsRolling || controller.Mode != PlayerControlMode.Normal || !ShouldRoll(impactSpeed)) return;
            var cfg = controller.Config;
            // Read before BeginExternalControl, which zeroes the controller's velocity.
            landingSpeed = controller.HorizontalVelocity.magnitude;
            Vector3 dir = controller.CameraForwardFlat();
            if (!controller.BeginExternalControl(PlayerControlMode.Rolling)) return;

            LastRollImpact = impactSpeed;
            LastLandingSpeed = landingSpeed;
            direction = dir;
            direction.y = 0f;
            direction.Normalize();
            controller.RollDirection = direction;

            useRoot = controller.RollClipLength > 0.05f;
            float playback = Mathf.Max(cfg.rollPlaybackSpeed, 0.1f);
            float duration = useRoot ? controller.RollClipLength / playback : cfg.rollFallbackDuration;
            // Carry the landing momentum: cover at least landingSpeed * duration, never less than the minimum distance.
            float wanted = Mathf.Max(cfg.rollMinDistance, landingSpeed * duration * cfg.rollMomentumMargin);
            if (useRoot)
            {
                float scale = Mathf.Clamp(wanted / Mathf.Max(cfg.rollClipDistance, 0.1f), 0.25f, cfg.rollMaxDistanceScale);
                controller.RootMotionScale = new Vector3(scale, 1f, scale);
                controller.RollAnimSpeed = playback;
            }
            else
            {
                fallbackDistance = Mathf.Max(cfg.rollFallbackDistance, wanted);
                fallbackDuration = duration;
                controller.RollAnimSpeed = 1f;
            }
            planned = duration + endGrace;
            fallbackPath = !useRoot;
            elapsed = 0f;
            prevS = 0f;
            blockedFrames = 0;
            startPosition = transform.position;
            IsRolling = true;
            controller.RaiseRollStarted(impactSpeed);
        }

        void Update()
        {
            if (!IsRolling) return;
            if (controller.Mode != PlayerControlMode.Rolling) { IsRolling = false; return; } // reset by disable/teleport

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            var cfg = controller.Config;
            elapsed += dt;

            // Turn quickly toward the roll direction (a few frames), without snapping.
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction, Vector3.up), cfg.rollTurnSpeed * dt);

            if (useRoot && !fallbackPath && !controller.RootMotionReceived && elapsed > 0.3f)
            {
                // Animator never delivered root motion: use the placeholder slide for what is left.
                fallbackPath = true;
                fallbackDistance = Mathf.Max(cfg.rollFallbackDistance, landingSpeed * planned);
                fallbackDuration = cfg.rollFallbackDuration;
                controller.RollAnimSpeed = 1f;
            }

            if (fallbackPath)
            {
                float duration = Mathf.Max(fallbackDuration, 0.01f);
                float s = Mathf.Clamp01(elapsed / duration);
                float dist = fallbackDistance * (Smooth(s) - Smooth(prevS));
                prevS = s;
                Vector3 before = transform.position;
                Vector3 delta = direction * dist + Vector3.down * (cfg.groundStickSpeed * dt);
                controller.ExternalMove(delta);
                float moved = Vector3.ProjectOnPlane(transform.position - before, Vector3.up).magnitude;
                blockedFrames = (dist > 0.005f && moved < dist * 0.2f) ? blockedFrames + 1 : 0;
                if (blockedFrames >= 3) { End(true, "blocked by geometry"); return; }
                if (s >= 1f) { End(true, "complete"); return; }
            }

            else if (controller.RootMotionReceived)
            {
                // Root-motion path: a wall absorbs the motion. Three starved frames in a row end the roll cleanly.
                bool starved = controller.LastRootMotionRequested > 0.005f && controller.LastRootMotionMoved < controller.LastRootMotionRequested * 0.2f;
                blockedFrames = starved ? blockedFrames + 1 : 0;
                if (blockedFrames >= 3) { End(true, "blocked by geometry"); return; }
            }

            if (!HasFloorBelow()) { End(false, "no floor"); return; }
            if (!fallbackPath && elapsed >= planned) { End(true, "complete"); return; }
            if (elapsed >= planned + cfg.rollTimeoutMargin) End(true, "timeout");
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        bool HasFloorBelow()
        {
            return Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, 0.9f, ~0, QueryTriggerInteraction.Ignore);
        }

        void End(bool grounded, string reason)
        {
            LastEndReason = reason;
            LastRollDistance = Vector3.ProjectOnPlane(transform.position - startPosition, Vector3.up);
            IsRolling = false;
            var cfg = controller.Config;
            float exit = Mathf.Min(Mathf.Max(cfg.rollExitSpeed, landingSpeed * cfg.rollExitSpeedFactor), cfg.sprintSpeed);
            if (reason == "blocked by geometry") exit = 0f; // a wall stops the momentum too
            LastExitSpeed = exit;
            controller.EndExternalControl(grounded, direction * exit, cfg.rollExitDeceleration);
            controller.RaiseRollEnded();
        }
    }
}
