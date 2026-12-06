using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Detects foot plants from the animated humanoid foot bones (JAM-046). Per foot, the height above the character root (in unscaled metres,
    /// so it works at any CharacterScale) is tracked: a foot that has swung up and comes back down to its own floor level plants. No distance
    /// or timer is involved, so steps follow whatever the locomotion clips do (walk, run, slow blend, turn in place). Tick it from LateUpdate,
    /// after the Animator has posed the rig. Plain class: owned and ticked by <see cref="PlayerAudio"/>; no allocation per frame.
    /// </summary>
    public sealed class FootPlantDetector
    {
        sealed class Foot
        {
            public Transform bone;
            public float floor = float.NaN;   // lowest recent height (follows slopes slowly upwards)
            public float peak;                // highest height since the last plant
            public bool swinging;
            public float lastPlant = -10f;
        }

        readonly Foot left = new Foot();
        readonly Foot right = new Foot();

        /// <summary>Raised on a plant: foot bone world position, 0 = left / 1 = right.</summary>
        public event Action<Vector3, int> Planted;

        // Unscaled-metre tunables (the clips' swing is about 0.10 to 0.15 m above the stance floor).
        const float LiftHeight = 0.055f;     // above floor = the foot has left the ground
        const float PlantHeight = 0.015f;    // back down to floor + this = contact (about the frame the sole arrives)
        const float FloorRise = 0.03f;       // m/s the floor estimate may creep up (slopes)
        const float MinInterval = 0.14f;     // per foot, seconds

        public bool HasBones => left.bone != null && right.bone != null;

        public bool Bind(Animator animator)
        {
            left.bone = right.bone = null;
            if (animator == null || !animator.isHuman) return false;
            left.bone = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            right.bone = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            Reset();
            return HasBones;
        }

        /// <summary>Forget swing state (not grounded, teleport, mode change) so no spurious plant fires when locomotion resumes.</summary>
        public void Reset()
        {
            left.floor = right.floor = float.NaN;
            left.swinging = right.swinging = false;
            left.peak = right.peak = 0f;
        }

        /// <summary>
        /// A plant from an external timeline (combat-stance strafe: the clips plant the left foot at phase 0.0, the right at 0.5). Ignored when that foot already planted
        /// within <see cref="TimedPlantGuard"/> seconds, so the geometric detection and the timed one never double up.
        /// </summary>
        public void ForcePlant(int index, float now)
        {
            if (!HasBones) return;
            Foot f = index == 0 ? left : right;
            if (now - f.lastPlant < TimedPlantGuard) return;
            f.lastPlant = now;
            f.swinging = false;
            Planted?.Invoke(f.bone.position, index);
        }

        const float TimedPlantGuard = 0.25f;

        /// <param name="active">Grounded locomotion: plants only fire while true.</param>
        public void Tick(Vector3 rootPos, float characterScale, float dt, float now, bool active)
        {
            if (!HasBones) return;
            if (!active) { Reset(); return; }
            float inv = 1f / Mathf.Max(0.01f, characterScale);
            Step(left, 0, rootPos, inv, dt, now);
            Step(right, 1, rootPos, inv, dt, now);
        }

        void Step(Foot f, int index, Vector3 rootPos, float inv, float dt, float now)
        {
            float h = (f.bone.position.y - rootPos.y) * inv;
            if (float.IsNaN(f.floor)) { f.floor = h; f.peak = h; return; }
            f.floor = Mathf.Min(h, f.floor + FloorRise * dt);
            if (h > f.peak) f.peak = h;
            if (!f.swinging)
            {
                if (h > f.floor + LiftHeight) { f.swinging = true; f.peak = h; }
                return;
            }
            if (h <= f.floor + PlantHeight && now - f.lastPlant >= MinInterval)
            {
                f.swinging = false;
                f.lastPlant = now;
                f.peak = h;
                Planted?.Invoke(f.bone.position, index);
            }
        }
    }
}
