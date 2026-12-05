using UnityEngine;

namespace GameJam
{
    /// <summary>Look sensitivity and pitch limits for <see cref="PlayerCameraRig"/>.</summary>
    [CreateAssetMenu(menuName = "GameJam/Player Camera Config", fileName = "PlayerCameraConfig")]
    public sealed class PlayerCameraConfig : ScriptableObject
    {
        [Header("Look")]
        [Tooltip("Degrees of rotation per pixel of mouse movement.")]
        [Min(0f)] public float mouseSensitivity = 0.12f;
        [Tooltip("Degrees per second at full right-stick deflection.")]
        [Min(0f)] public float gamepadSensitivity = 160f;
        public bool invertY;

        [Header("Pitch (degrees, positive = camera above the target looking down)")]
        [Range(-80f, 80f)] public float minPitch = -20f;
        [Range(-80f, 89f)] public float maxPitch = 65f;
        [Range(-80f, 89f)] public float startPitch = 18f;

        [Header("Recentering")]
        [Tooltip("Cinemachine's orbital axes recenter behind the target after a pause in look input by default. " +
                 "Off keeps the camera exactly where the player left it, which keeps camera-relative movement stable.")]
        public bool autoRecenter;

        [Header("Hang and climb framing (while the player is hanging or climbing a ledge)")]
        [Tooltip("Extra orbit radius in metres, blended in while hanging or climbing, so the character reads clearly against the wall.")]
        [Min(0f)] public float hangExtraRadius = 1.5f;
        [Tooltip("Metres the look-at target is raised while hanging, so the hands and ledge stay in frame.")]
        public float hangTargetRaise = 0.8f;
        [Tooltip("The camera swings behind the player while hanging if it is more than this many degrees off the facing direction, so it is never on the wall's far side.")]
        [Range(0f, 180f)] public float hangMaxYawOffset = 70f;
        [Tooltip("Degrees per second the camera swings round while hanging.")]
        [Min(0f)] public float hangYawSpeed = 180f;
        [Tooltip("Seconds to blend the hang framing in and out.")]
        [Min(0.01f)] public float hangBlendTime = 0.35f;

        [Header("Cursor")]
        public bool lockCursorOnStart = true;
    }
}
