using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Tunables for the surface-aware dust and debris (JAM-044). One asset, shared by every PlayerSurfaceFx.
    /// Per-run state lives on PlayerSurfaceFx; nothing here changes at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "SurfaceFxConfig", menuName = "GameJam/VFX/Surface FX Config")]
    public sealed class SurfaceFxConfig : ScriptableObject
    {
        /// <summary>One look per surface. Particle counts are expected values (3.4 means 3, plus a 40% chance of a 4th).</summary>
        [Serializable]
        public sealed class SurfaceProfile
        {
            public SurfaceType surface;
            [Header("Dust puff (soft flipbook, alpha = peak opacity)")]
            public Color dustColor = new Color(0.5f, 0.4f, 0.3f, 0.25f);
            public float dustWalk = 1f;
            public float dustSprint = 3f;
            public Vector2 dustSize = new Vector2(0.22f, 0.38f);
            [Header("Flecks (small hard billboards: green blades, grit, chips)")]
            public Color fleckColor = new Color(0.4f, 0.3f, 0.2f, 1f);
            public float fleckWalk = 0.3f;
            public float fleckSprint = 1.5f;
            [Header("Pebbles (tiny meshes, rock only by default)")]
            public Color pebbleColor = new Color(0.45f, 0.45f, 0.43f, 1f);
            public float pebbleWalk;
            public float pebbleSprint;
            [Header("Climbing")]
            [Tooltip("0..1 multiplier on crumble/grit when climbing or shimmying on this material.")]
            [Range(0f, 1.5f)] public float grit = 0.6f;
        }

        [Header("Global")]
        [Tooltip("Uniform size multiplier for sizes, speeds and spawn offsets. Set to 1.3 when the character is 1.3x (JAM-043).")]
        [Min(0.1f)] public float sizeScale = 1f;
        [Tooltip("Master multiplier on counts and opacity. 0 disables the effect.")]
        [Range(0f, 2f)] public float intensity = 1f;
        [Tooltip("Layers the ground and wall probes hit.")]
        public LayerMask surfaceMask = ~0;
        [Tooltip("Climbing on a surface that resolves to Default is treated as Rock grit (the temples are stone).")]
        public bool climbDefaultIsRock = true;

        [Header("Footsteps (speed01 from PlayerAudio.Footstep)")]
        [Range(0f, 1f)] public float walkSpeed01 = 0.35f;
        [Range(0f, 1f)] public float sprintSpeed01 = 0.9f;
        [Tooltip("Ignore a second step event inside this many seconds.")]
        public float minStepInterval = 0.08f;
        [Tooltip("Steps slower than this (speed01) emit nothing, so creeping and idle stay clean.")]
        [Range(0f, 0.5f)] public float minStepSpeed01 = 0.05f;

        [Header("Landing ring")]
        public Vector2Int ringCount = new Vector2Int(7, 16);
        public Vector2 ringSpeed = new Vector2(0.7f, 2.4f);
        public Vector2 ringSize = new Vector2(0.26f, 0.5f);
        [Tooltip("impact01 below this emits nothing.")]
        [Range(0f, 0.5f)] public float ringMinImpact01 = 0.12f;
        [Tooltip("Roll-height impact speed (m/s) that maps to impact01 = 1 for the roll start puff.")]
        public float rollImpactReference = 14f;

        [Header("Roll trail")]
        public float rollTrailInterval = 0.07f;
        public float rollTrailDust = 1.6f;

        [Header("Climbing (hands)")]
        public float shimmyInterval = 0.24f;
        [Tooltip("Delay after the grab/pull-up event before the burst, so the IK hands have reached the wall.")]
        public float handBurstDelay = 0.12f;
        public float edgeCatchHandDelay = 0.22f;
        public float crumblePebbles = 3f;
        public float crumbleFlecks = 6f;
        public float crumbleDust = 1.5f;

        [Header("Wall run (feet)")]
        public float wallRunScuffInterval = 0.16f;
        public float wallRunScuffDust = 1.4f;

        public SurfaceProfile[] profiles = CreateDefaultProfiles();

        public SurfaceProfile Get(SurfaceType t)
        {
            int i = (int)t;
            if (profiles == null || profiles.Length == 0) return null;
            if (i < 0 || i >= profiles.Length) i = profiles.Length - 1;
            return profiles[i];
        }

        void Reset() { profiles = CreateDefaultProfiles(); }

        static SurfaceProfile P(SurfaceType s, Color dust, float dw, float ds, Vector2 size, Color fleck, float fw, float fs, Color pebble, float pw, float ps, float grit)
        {
            return new SurfaceProfile
            {
                surface = s, dustColor = dust, dustWalk = dw, dustSprint = ds, dustSize = size,
                fleckColor = fleck, fleckWalk = fw, fleckSprint = fs,
                pebbleColor = pebble, pebbleWalk = pw, pebbleSprint = ps, grit = grit
            };
        }

        /// <summary>Order matches the SurfaceType enum: Dirt, Path, Grass, Rock, Wood, Default.</summary>
        public static SurfaceProfile[] CreateDefaultProfiles()
        {
            return new[]
            {
                P(SurfaceType.Dirt,    new Color(0.40f, 0.29f, 0.19f, 0.30f), 1.2f, 3.2f, new Vector2(0.22f, 0.38f), new Color(0.35f, 0.25f, 0.16f, 1f), 0.3f, 1.5f, new Color(0.35f, 0.30f, 0.25f, 1f), 0f, 0.3f, 0.6f),
                P(SurfaceType.Path,    new Color(0.58f, 0.47f, 0.34f, 0.32f), 1.6f, 4.0f, new Vector2(0.24f, 0.42f), new Color(0.50f, 0.40f, 0.30f, 1f), 0.4f, 2.0f, new Color(0.45f, 0.40f, 0.34f, 1f), 0f, 0.5f, 0.6f),
                P(SurfaceType.Grass,   new Color(0.34f, 0.38f, 0.22f, 0.08f), 0.3f, 0.9f, new Vector2(0.18f, 0.30f), new Color(0.28f, 0.50f, 0.16f, 1f), 1.5f, 4.0f, new Color(0.3f, 0.3f, 0.2f, 1f),   0f, 0f,   0.4f),
                P(SurfaceType.Rock,    new Color(0.62f, 0.62f, 0.60f, 0.18f), 0.7f, 1.8f, new Vector2(0.16f, 0.30f), new Color(0.50f, 0.50f, 0.48f, 1f), 1.0f, 2.5f, new Color(0.45f, 0.45f, 0.43f, 1f), 0.8f, 2.0f, 1.0f),
                P(SurfaceType.Wood,    new Color(0.50f, 0.38f, 0.25f, 0.12f), 0.5f, 1.2f, new Vector2(0.16f, 0.28f), new Color(0.42f, 0.30f, 0.18f, 1f), 1.0f, 2.0f, new Color(0.4f, 0.3f, 0.2f, 1f),    0f, 0f,   0.5f),
                P(SurfaceType.Default, new Color(0.65f, 0.62f, 0.55f, 0.16f), 0.8f, 2.0f, new Vector2(0.18f, 0.32f), new Color(0.50f, 0.48f, 0.42f, 1f), 0.3f, 1.0f, new Color(0.45f, 0.43f, 0.4f, 1f),  0f, 0f,   0.8f),
            };
        }
    }
}
