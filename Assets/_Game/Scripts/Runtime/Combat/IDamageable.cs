using UnityEngine;

namespace GameJam
{
    /// <summary>Which side of the victim the attack came from, relative to the way the victim faces (JAM-051). Values match the Animator "HitDir" parameter.</summary>
    public enum HitDirection { Front = 0, Back = 1, Left = 2, Right = 3 }

    /// <summary>The reaction the victim plays for one hit (JAM-051).</summary>
    public enum HitReaction
    {
        /// <summary>Damage and sound only: the victim is on a rope, ledge, roll, vault, wall run or already staggered.</summary>
        None,
        /// <summary>Standing still: whole-body hit on the base layer, movement held for a moment.</summary>
        LightBase,
        /// <summary>Moving or airborne: the hit plays on the UpperBody mask layer, the legs keep going.</summary>
        LightUpper,
        /// <summary>Knockback: root-motion stagger, movement locked until it ends.</summary>
        Heavy,
        /// <summary>Fatal hit: death clip, input locked until the respawn.</summary>
        Death
    }

    /// <summary>Everything a listener needs to know about one accepted hit. Passed by value, never stored by the sender.</summary>
    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly Vector3 SourcePosition;
        public readonly bool Knockback;
        public readonly bool Heavy;
        public readonly HitDirection Direction;
        /// <summary>Signed angle (degrees, flat) from the victim's forward to the attacker: positive = to the right.</summary>
        public readonly float AngleDegrees;
        public readonly HitReaction Reaction;
        public readonly float HealthAfter;

        public DamageInfo(float amount, Vector3 sourcePosition, bool knockback, bool heavy, HitDirection direction, float angle, HitReaction reaction, float healthAfter)
        {
            Amount = amount; SourcePosition = sourcePosition; Knockback = knockback; Heavy = heavy;
            Direction = direction; AngleDegrees = angle; Reaction = reaction; HealthAfter = healthAfter;
        }
    }

    /// <summary>
    /// Anything an attack can hurt (JAM-051). The player implements it with <see cref="PlayerHealth"/>; an enemy owner can implement it too.
    /// An attacker calls: <c>if (target.GetComponentInParent&lt;IDamageable&gt;() is { } d) d.TakeDamage(20f, transform.position);</c>
    /// </summary>
    public interface IDamageable
    {
        bool IsDead { get; }
        /// <summary>
        /// Applies one hit. <paramref name="sourcePosition"/> is the attacker's world position (it decides the reaction direction),
        /// <paramref name="knockback"/> asks for the heavy reaction whatever the amount. Returns false when the hit was ignored
        /// (dead, invulnerable, zero damage).
        /// </summary>
        bool TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false);
    }
}
