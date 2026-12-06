using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Three persistent world-space Particle Systems (soft dust, hard flecks, tiny pebbles) that callers emit into
    /// with EmitParams. Nothing is instantiated per effect and nothing allocates. The root must sit at the world
    /// origin with identity rotation and scale so EmitParams positions are world positions.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceFxPool : MonoBehaviour
    {
        [SerializeField] ParticleSystem dust;
        [SerializeField] ParticleSystem fleck;
        [SerializeField] ParticleSystem pebble;
        [Tooltip("Multiplier on the size callers pass for flecks. The callers' 2 to 4 cm values were under three pixels at the gameplay camera (JAM-046).")]
        [SerializeField, Min(0.5f)] float fleckSizeBoost = 2.4f;

        public int AliveCount => (dust != null ? dust.particleCount : 0) + (fleck != null ? fleck.particleCount : 0) + (pebble != null ? pebble.particleCount : 0);

        void OnEnable()
        {
            Begin(dust); Begin(fleck); Begin(pebble);
        }

        void OnDisable()
        {
            End(dust); End(fleck); End(pebble);
        }

        static void Begin(ParticleSystem ps)
        {
            if (ps != null && !ps.isPlaying) ps.Play(false);
        }

        static void End(ParticleSystem ps)
        {
            if (ps != null) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>Remove every live particle (respawn, scene reset).</summary>
        public void Clear()
        {
            if (dust != null) dust.Clear(false);
            if (fleck != null) fleck.Clear(false);
            if (pebble != null) pebble.Clear(false);
        }

        public void Dust(Vector3 pos, Vector3 vel, float size, Color32 color, float life, float rotationDeg, float spinDeg)
        {
            if (dust == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, velocity = vel, startSize = size, startColor = color, startLifetime = life,
                rotation = rotationDeg, angularVelocity = spinDeg
            };
            dust.Emit(ep, 1);
        }

        public void Fleck(Vector3 pos, Vector3 vel, float size, Color32 color, float life)
        {
            if (fleck == null) return;
            var ep = new ParticleSystem.EmitParams { position = pos, velocity = vel, startSize = size * fleckSizeBoost, startColor = color, startLifetime = life };
            fleck.Emit(ep, 1);
        }

        public void Pebble(Vector3 pos, Vector3 vel, float size, Color32 color, float life, Vector3 rotationDeg, Vector3 spinDeg)
        {
            if (pebble == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, velocity = vel, startSize = size, startColor = color, startLifetime = life,
                rotation3D = rotationDeg, angularVelocity3D = spinDeg
            };
            pebble.Emit(ep, 1);
        }
    }
}
