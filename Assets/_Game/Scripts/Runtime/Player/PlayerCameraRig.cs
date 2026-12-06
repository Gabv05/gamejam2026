using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// Feeds the Look action into a CinemachineOrbitalFollow (clamped pitch) and manages cursor lock.
    /// Lives in the scene beside the CinemachineCamera, not in the Player prefab, so the prefab opens alone.
    /// Runs in Update, before the Brain's LateUpdate, so camera and character stay in step.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCameraRig : MonoBehaviour
    {
        [SerializeField] PlayerCameraConfig config;
        [SerializeField] CinemachineOrbitalFollow orbital;
        [SerializeField] InputActionReference lookAction;
        [Tooltip("Optional. When set, teleports keep the camera from sweeping across the map.")]
        [SerializeField] PlayerController player;

        float baseRadius;
        Vector3 baseTargetOffset;
        float hangBlend;
        bool wantCursorLocked;
        bool lockedBeforeMenu;
        bool ready;

        void OnEnable()
        {
            ready = config != null && orbital != null && lookAction != null;
            if (!ready)
            {
                Debug.LogError($"{nameof(PlayerCameraRig)} on '{name}' needs config, orbital follow and look action.", this);
                enabled = false;
                return;
            }

            lookAction.action.Enable();
            baseRadius = orbital.Radius;
            baseTargetOffset = orbital.TargetOffset;
            hangBlend = 0f;

            InputAxis v = orbital.VerticalAxis;
            v.Range = new Vector2(config.minPitch, config.maxPitch);
            v.Center = config.startPitch;
            v.Value = Mathf.Clamp(config.startPitch, config.minPitch, config.maxPitch);
            v.Recentering.Enabled = config.autoRecenter;
            orbital.VerticalAxis = v;

            InputAxis h0 = orbital.HorizontalAxis;
            h0.Recentering.Enabled = config.autoRecenter;
            orbital.HorizontalAxis = h0;

            if (player != null) player.Teleported += OnPlayerTeleported;
            SetCursorLocked(config.lockCursorOnStart);
        }

        void OnDisable()
        {
            if (player != null) player.Teleported -= OnPlayerTeleported;
            if (orbital != null && ready) { orbital.Radius = baseRadius; orbital.TargetOffset = baseTargetOffset; }
            if (lookAction != null && lookAction.action != null) lookAction.action.Disable();
            if (ready) SetCursorLocked(false);
            ready = false;
        }

        void OnPlayerTeleported(Vector3 delta)
        {
            if (player != null && player.CameraTarget != null)
                CinemachineCore.OnTargetObjectWarped(player.CameraTarget, delta);
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused && ready && wantCursorLocked) ApplyCursor(true);
        }

        void Update()
        {
            if (!ready || MenuOpen) return; // a menu owns the cursor and the look input (JAM-069)

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (wantCursorLocked && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                SetCursorLocked(false);
            else if (!wantCursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);

            UpdateHangFraming();

            if (!wantCursorLocked) return;

            Vector2 look = lookAction.action.ReadValue<Vector2>();
            if (look == Vector2.zero) return;

            InputControl active = lookAction.action.activeControl;
            bool isStick = active != null && active.device is Gamepad;
            float scale = isStick ? config.gamepadSensitivity * Mathf.Min(Time.unscaledDeltaTime, 0.05f) : config.mouseSensitivity;

            InputAxis h = orbital.HorizontalAxis;
            h.Value = h.ClampValue(h.Value + look.x * scale);
            orbital.HorizontalAxis = h;

            InputAxis v = orbital.VerticalAxis;
            float dy = look.y * scale * (config.invertY ? 1f : -1f);
            v.Value = v.ClampValue(v.Value + dy);
            orbital.VerticalAxis = v;
        }

        // Hanging puts the character against a wall: pull back, raise the target and keep the camera on the player's side of the wall.
        void UpdateHangFraming()
        {
            bool hang = player != null && (player.IsHanging || player.IsClimbing);
            float step = Time.unscaledDeltaTime / config.hangBlendTime;
            hangBlend = Mathf.MoveTowards(hangBlend, hang ? 1f : 0f, step);
            float eased = Mathf.SmoothStep(0f, 1f, hangBlend);
            orbital.Radius = baseRadius + config.hangExtraRadius * eased;
            orbital.TargetOffset = baseTargetOffset + Vector3.up * (config.hangTargetRaise * eased);

            if (!hang) return;
            float facing = player.transform.eulerAngles.y;
            InputAxis h = orbital.HorizontalAxis;
            float diff = Mathf.DeltaAngle(facing, h.Value);
            float excess = Mathf.Abs(diff) - config.hangMaxYawOffset;
            if (excess <= 0f) return;
            float move = Mathf.Min(excess, config.hangYawSpeed * Time.unscaledDeltaTime);
            h.Value = h.ClampValue(h.Value - Mathf.Sign(diff) * move);
            orbital.HorizontalAxis = h;
        }

        /// <summary>A UI menu is open: the cursor is free, look input and the Esc/click toggle are ignored.</summary>
        public bool MenuOpen { get; private set; }

        /// <summary>Opening remembers the lock state and frees the cursor; closing restores it (JAM-069 pause menu).</summary>
        public void SetMenuOpen(bool open)
        {
            if (open == MenuOpen) return;
            MenuOpen = open;
            if (!ready) return;
            if (open) { lockedBeforeMenu = wantCursorLocked; SetCursorLocked(false); }
            else SetCursorLocked(lockedBeforeMenu || config.lockCursorOnStart);
        }

        void SetCursorLocked(bool locked)
        {
            wantCursorLocked = locked;
            ApplyCursor(locked);
        }

        static void ApplyCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
