using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>One swing of the combo. Id is unique per swing for the whole session (use it to de-duplicate hits).</summary>
    public readonly struct MeleeSwing
    {
        public readonly int Id;
        /// <summary>1..3.</summary>
        public readonly int Step;
        public readonly bool Air;

        public MeleeSwing(int id, int step, bool air) { Id = id; Step = step; Air = air; }
    }

    /// <summary>
    /// JAM-033 knife melee: a 3-click combo on the Attack action, on the ground (standing, walking, running, sprinting) and in the air.
    /// Spec: Docs/Mechanics/KnifeMelee.md. Lives on the Player root next to <see cref="PlayerController"/>; tunables come from <see cref="KnifeConfig"/>,
    /// per-run state lives here. Animation is driven by <see cref="PlayerAnimatorDriver"/> (parameters Attack, ComboStep, AttackAir, Attacking, KnifeEquipped).
    ///
    /// Timeline of one swing (seconds from its start, <see cref="KnifeConfig.Step"/>): hitStart..hitEnd raises <see cref="OnHitWindowStart"/> / <see cref="OnHitWindowEnd"/>,
    /// comboOpen..comboClose accepts the chain click, duration ends the swing. A click in (comboOpen - inputBuffer .. comboClose) chains to the next swing at
    /// max(click, comboOpen). Any other click (too late, or on swing 3) is kept for inputBuffer seconds and starts a new swing 1 the moment the current swing ends.
    /// The air or ground variant is chosen at the start of every swing.
    ///
    /// Only <see cref="PlayerControlMode.Normal"/> allows swings: hanging, climbing, rolling, vaulting, rope swinging and wall running block a start and
    /// cancel a swing in progress. Teleport (restart), disable and a missing config/action reset everything. Nothing here moves the player except an
    /// optional short facing snap at swing start and <see cref="PlayerController.MoveSpeedMultiplier"/>; there is no turn-lock.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(20)] // after PlayerController (mode, grounded of this frame), before PlayerAnimatorDriver (50)
    public sealed class PlayerMelee : MonoBehaviour
    {
        const float MaxDt = 0.05f;
        const float Never = -999f;

        [Header("Config (required)")]
        [SerializeField] KnifeConfig config;

        [Header("Input (Player map of InputSystem_Actions)")]
        [SerializeField] InputActionReference attackAction;

        [Header("Links (auto-found when empty)")]
        [SerializeField] PlayerController controller;

        // ---- Read-only state contract (animator driver, UI, future damage) ------------------
        /// <summary>0 = idle, otherwise the swing in progress (1..3).</summary>
        public int ComboStep { get; private set; }
        public bool IsSwinging => ComboStep > 0;
        /// <summary>The variant of the swing in progress (chosen at its start).</summary>
        public bool SwingIsAir { get; private set; }
        /// <summary>Seconds since the current swing started.</summary>
        public float SwingTime { get; private set; }
        public bool HitWindowOpen { get; private set; }
        /// <summary>The swing in progress (default struct when idle).</summary>
        public MeleeSwing Current => IsSwinging ? new MeleeSwing(swingId, ComboStep, SwingIsAir) : default;
        public KnifeConfig Config => config;

        /// <summary>A swing began (including each chained swing).</summary>
        public event Action<MeleeSwing> SwingStarted;
        /// <summary>A swing ended; true = cancelled (mode change, teleport, disable) rather than played out or chained.</summary>
        public event Action<MeleeSwing, bool> SwingEnded;
        /// <summary>The blade can hurt now. Subscribe here for damage; <see cref="DoHitCheck"/> is the per-frame hook.</summary>
        public event Action<MeleeSwing> OnHitWindowStart;
        public event Action<MeleeSwing> OnHitWindowEnd;

        int swingId;
        bool chainQueued;
        float restartClickTime = Never;
        float airborneTime;
        float snapRemaining;
        float snapRate;
        bool ready;
        bool subscribed;

        void Reset()
        {
            controller = GetComponent<PlayerController>();
        }

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            ready = Validate();
            if (!ready) { enabled = false; return; }

            attackAction.action.Enable();
            controller.Teleported += OnTeleported;
            subscribed = true;
            ClearState();
        }

        void OnDisable()
        {
            Cancel(); // raises SwingEnded(cancelled) while subscribers still exist
            ClearState();
            if (subscribed && controller != null) controller.Teleported -= OnTeleported;
            subscribed = false;
            if (attackAction != null && attackAction.action != null) attackAction.action.Disable();
            ApplyMultiplier(1f);
        }

        void OnDestroy()
        {
            // Idempotent: OnDisable may already have run.
            SwingStarted = null;
            SwingEnded = null;
            OnHitWindowStart = null;
            OnHitWindowEnd = null;
        }

        bool Validate()
        {
            if (config == null)
            {
                Debug.LogError($"{nameof(PlayerMelee)} on '{name}' has no {nameof(KnifeConfig)} assigned.", this);
                return false;
            }
            if (attackAction == null || attackAction.action == null)
            {
                Debug.LogError($"{nameof(PlayerMelee)} on '{name}' needs the Attack input action reference (Player map).", this);
                return false;
            }
            if (controller == null)
            {
                Debug.LogError($"{nameof(PlayerMelee)} on '{name}' needs a {nameof(PlayerController)} on the same object.", this);
                return false;
            }
            return true;
        }

        // ---- Public API -----------------------------------------------------------------------

        /// <summary>Same as an Attack press this frame (tests, AI, UI buttons). Ignored while a mode blocks melee.</summary>
        public void RequestAttack()
        {
            if (ready && ModeAllows()) OnClick();
        }

        /// <summary>Ends any swing and forgets queued clicks. Called by restart/teleport and by disable.</summary>
        public void ResetCombo()
        {
            Cancel();
            ClearState();
        }

        // ---- Update ---------------------------------------------------------------------------

        void Update()
        {
            if (!ready) return;
            if (!controller.isActiveAndEnabled) { ResetCombo(); return; }
            float dt = Mathf.Min(Time.deltaTime, MaxDt);
            bool allowed = ModeAllows();

            airborneTime = controller.IsGrounded ? 0f : airborneTime + dt;

            if (!allowed)
            {
                if (IsSwinging) Cancel();     // hang, climb, roll, vault, rope or wall run took over mid-swing
                restartClickTime = Never;
            }
            else if (attackAction.action.WasPressedThisFrame())
            {
                OnClick();
            }

            if (IsSwinging) Tick(dt);

            ApplySnap(dt);
            ApplyMultiplier(IsSwinging && controller.IsGrounded ? config.groundMoveMultiplier : 1f);
        }

        bool ModeAllows() => controller != null && controller.Mode == PlayerControlMode.Normal && !controller.InHitStun; // JAM-051: no swings during a hit reaction

        void OnClick()
        {
            if (!IsSwinging)
            {
                Begin(1);
                return;
            }
            var s = config.Get(ComboStep, SwingIsAir);
            if (ComboStep < 3 && s.HasWindow && !chainQueued && SwingTime >= s.comboOpen - config.inputBuffer && SwingTime <= s.comboClose)
                chainQueued = true;                    // chains at max(now, comboOpen)
            else if (!chainQueued)
                restartClickTime = Time.time;          // late or last-swing click: starts a new swing 1 when this one ends
        }

        void Tick(float dt)
        {
            var s = config.Get(ComboStep, SwingIsAir);
            float prev = SwingTime;
            SwingTime += dt;

            if (!HitWindowOpen && s.hitEnd > s.hitStart && SwingTime >= s.hitStart && prev < s.hitEnd)
            {
                HitWindowOpen = true;
                OnHitWindowStart?.Invoke(Current);
            }
            if (HitWindowOpen)
            {
                DoHitCheck(Current);
                if (SwingTime >= s.hitEnd)
                {
                    HitWindowOpen = false;
                    OnHitWindowEnd?.Invoke(Current);
                }
            }

            if (chainQueued && s.HasWindow && SwingTime >= s.comboOpen)
            {
                Begin(ComboStep + 1);
                return;
            }
            if (SwingTime >= s.duration)
            {
                FinishCurrent(false);
                if (Time.time - restartClickTime <= config.inputBuffer && ModeAllows()) Begin(1);
                restartClickTime = Never;
            }
        }

        /// <summary>
        /// Per-frame hook while the hit window is open. Empty on purpose: there are no enemies yet. A damage system sweeps from the previous to the current
        /// <c>KnifeHolder.Tip</c> position (a capsule or overlap sphere), de-duplicating by <see cref="MeleeSwing.Id"/>, or just uses <see cref="OnHitWindowStart"/>/<see cref="OnHitWindowEnd"/>.
        /// </summary>
        void DoHitCheck(MeleeSwing swing) { }

        // ---- Swing lifecycle --------------------------------------------------------------------

        void Begin(int step)
        {
            if (IsSwinging) FinishCurrent(false);
            swingId++;
            ComboStep = Mathf.Clamp(step, 1, 3);
            SwingIsAir = ChooseAir();
            SwingTime = 0f;
            chainQueued = false;
            restartClickTime = Never;
            HitWindowOpen = false;
            StartSnap();
            SwingStarted?.Invoke(Current);
        }

        void FinishCurrent(bool cancelled)
        {
            if (!IsSwinging) return;
            var swing = Current;
            if (HitWindowOpen)
            {
                HitWindowOpen = false;
                OnHitWindowEnd?.Invoke(swing);
            }
            ComboStep = 0;
            SwingTime = 0f;
            chainQueued = false;
            SwingEnded?.Invoke(swing, cancelled);
        }

        void Cancel()
        {
            FinishCurrent(true);
            snapRemaining = 0f;
        }

        void ClearState()
        {
            ComboStep = 0;
            SwingTime = 0f;
            SwingIsAir = false;
            HitWindowOpen = false;
            chainQueued = false;
            restartClickTime = Never;
            airborneTime = 0f;
            snapRemaining = 0f;
        }

        void OnTeleported(Vector3 delta) => ResetCombo();

        bool ChooseAir()
        {
            if (controller.IsGrounded) return false;
            return controller.VerticalVelocity > 0.1f || airborneTime >= config.airVariantDelay;
        }

        // ---- Facing snap and movement slow ---------------------------------------------------

        void StartSnap()
        {
            snapRemaining = 0f;
            var mode = config.snapMode;
            if (mode == KnifeConfig.SnapMode.None || config.snapMaxAngle <= 0f) return;

            Vector3 move = controller.HorizontalVelocity;
            move.y = 0f;
            Vector3 dir = Vector3.zero;
            bool moving = move.magnitude >= config.snapMinMoveSpeed;
            if (mode == KnifeConfig.SnapMode.MoveDirection || (mode == KnifeConfig.SnapMode.MoveElseCamera && moving))
            {
                if (moving) dir = move;                 // MoveDirection while standing still keeps the current facing
            }
            else
            {
                dir = controller.CameraForwardFlat();
            }
            if (dir.sqrMagnitude < 1e-4f) return;

            float angle = Vector3.SignedAngle(transform.forward, dir, Vector3.up);
            snapRemaining = Mathf.Clamp(angle, -config.snapMaxAngle, config.snapMaxAngle);
            snapRate = config.snapDuration > 0f ? Mathf.Abs(snapRemaining) / config.snapDuration : float.MaxValue;
        }

        void ApplySnap(float dt)
        {
            if (Mathf.Abs(snapRemaining) < 0.01f) { snapRemaining = 0f; return; }
            float step = Mathf.Min(Mathf.Abs(snapRemaining), snapRate * dt);
            float delta = Mathf.Sign(snapRemaining) * step;
            transform.Rotate(0f, delta, 0f, Space.World);
            snapRemaining -= delta;
        }

        void ApplyMultiplier(float value)
        {
            if (controller != null) controller.MoveSpeedMultiplier = value; // written every frame: the controller resets it to 1 on teleport/enable
        }
    }
}
