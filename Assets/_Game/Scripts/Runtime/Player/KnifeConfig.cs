using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-033 knife melee tunables, shared by every Player prefab variant (same pattern as PlayerMovementConfig / RopeSwingConfig).
    /// A ScriptableObject rather than fields on <see cref="PlayerMelee"/>: the modeller's per-clip frame report (hit, combo window, recovery) is
    /// pasted into one asset without opening the Player prefab, and the timings are definitions, never per-run state (that stays on PlayerMelee).
    /// All times are seconds from the start of the swing at playback speed 1. Defaults are PLACEHOLDERS until the modeller reports the real frames.
    /// </summary>
    [CreateAssetMenu(menuName = "GameJam/Knife Config", fileName = "KnifeConfig")]
    public sealed class KnifeConfig : ScriptableObject
    {
        /// <summary>Timing of one swing. duration = clip length (the swing ends there); recovery = comboClose..duration.</summary>
        [Serializable]
        public struct Step
        {
            [Tooltip("Whole swing including recovery, seconds. Keep equal to the clip length (the driver warns when it differs by more than 0.05 s).")]
            public float duration;
            [Tooltip("Hit window opens / closes (damage hook). OnHitWindowStart / OnHitWindowEnd fire at these times.")]
            public float hitStart, hitEnd;
            [Tooltip("Combo window: a click between (comboOpen - inputBuffer) and comboClose chains to the next swing at max(click time, comboOpen). comboClose <= comboOpen means no window (swing 3).")]
            public float comboOpen, comboClose;

            public bool HasWindow => comboClose > comboOpen;
        }

        [Header("Ground swings 1..3 (standing, walking, running, sprinting)")]
        public Step[] groundSteps =
        {
            new Step { duration = 0.45f, hitStart = 0.10f, hitEnd = 0.22f, comboOpen = 0.22f, comboClose = 0.38f },
            new Step { duration = 0.45f, hitStart = 0.10f, hitEnd = 0.22f, comboOpen = 0.22f, comboClose = 0.38f },
            new Step { duration = 0.65f, hitStart = 0.18f, hitEnd = 0.34f, comboOpen = 0f, comboClose = 0f }
        };

        [Header("Air swings 1..3 (jump or fall)")]
        public Step[] airSteps =
        {
            new Step { duration = 0.45f, hitStart = 0.10f, hitEnd = 0.22f, comboOpen = 0.22f, comboClose = 0.38f },
            new Step { duration = 0.45f, hitStart = 0.10f, hitEnd = 0.22f, comboOpen = 0.22f, comboClose = 0.38f },
            new Step { duration = 0.65f, hitStart = 0.18f, hitEnd = 0.34f, comboOpen = 0f, comboClose = 0f }
        };

        [Header("Damage (JAM-080): one forward overlap per swing, every IDamageable hit once per swing during the hit window")]
        [Tooltip("Damage of swing 1, 2 and 3 (the last entry is reused if the array is shorter).")]
        public float[] damagePerSwing = { 34f, 34f, 40f };
        [Tooltip("Metres from the hit origin (character at 1.3x scale). The target's nearest surface point must be inside this distance.")]
        [Min(0.1f)] public float reach = 1.8f;
        [Tooltip("Total width of the cone in front of the player, degrees (180 = a half circle, 360 = all round).")]
        [Range(10f, 360f)] public float arcDegrees = 120f;
        [Tooltip("Height of the hit origin above the player's feet, metres (chest height at 1.3x scale).")]
        [Min(0f)] public float originHeight = 1.2f;
        [Tooltip("Layers the overlap looks at. The player's own colliders are always skipped.")]
        public LayerMask hitMask = ~0;
        [Tooltip("Swing 3 asks the target for the heavy knockback reaction.")]
        public bool knockbackOnLastSwing = true;

        [Header("Input")]
        [Tooltip("A click this long before the combo window opens (or during the recovery of the last swing) is kept and fires when allowed.")]
        [Min(0f)] public float inputBuffer = 0.25f;

        [Header("Movement while swinging")]
        [Tooltip("Top-speed multiplier on the ground while a swing is active (1 = no slow). Air movement is never slowed.")]
        [Range(0.3f, 1f)] public float groundMoveMultiplier = 0.85f;
        [Tooltip("Continuous airborne seconds before a new swing uses the air variant (a rising jump counts at once). Hides edge flicker, like the driver's fallEntryDelay.")]
        [Min(0f)] public float airVariantDelay = 0.08f;

        public enum SnapMode { None, MoveDirection, CameraForward, MoveElseCamera }

        [Header("Facing at swing start (no turn-lock afterwards)")]
        public SnapMode snapMode = SnapMode.MoveElseCamera;
        [Tooltip("Largest turn applied at swing start, degrees.")]
        [Range(0f, 180f)] public float snapMaxAngle = 180f;
        [Tooltip("Seconds the snap takes. 0 = instant.")]
        [Min(0f)] public float snapDuration = 0.08f;
        [Tooltip("Horizontal speed (m/s) at or above which MoveElseCamera uses the movement direction instead of the camera forward.")]
        [Min(0f)] public float snapMinMoveSpeed = 0.5f;

        /// <summary>Damage of swing 1..3 (clamped to the array; 0 when the array is empty).</summary>
        public float DamageFor(int step)
        {
            if (damagePerSwing == null || damagePerSwing.Length == 0) return 0f;
            return damagePerSwing[Mathf.Clamp(step - 1, 0, damagePerSwing.Length - 1)];
        }

        /// <summary>Timing for swing 1..3 (clamped) of the ground or air set. Falls back to a safe default if an array is empty.</summary>
        public Step Get(int step, bool air)
        {
            var set = air ? airSteps : groundSteps;
            if (set == null || set.Length == 0) return new Step { duration = 0.45f, hitStart = 0.1f, hitEnd = 0.22f };
            return set[Mathf.Clamp(step - 1, 0, set.Length - 1)];
        }

        void OnValidate()
        {
            Fix(groundSteps);
            Fix(airSteps);
        }

        static void Fix(Step[] set)
        {
            if (set == null) return;
            for (int i = 0; i < set.Length; i++)
            {
                var s = set[i];
                s.duration = Mathf.Max(0.1f, s.duration);
                s.hitStart = Mathf.Clamp(s.hitStart, 0f, s.duration);
                s.hitEnd = Mathf.Clamp(s.hitEnd, s.hitStart, s.duration);
                s.comboOpen = Mathf.Clamp(s.comboOpen, 0f, s.duration);
                s.comboClose = Mathf.Clamp(s.comboClose, 0f, s.duration);
                set[i] = s;
            }
        }
    }
}
