using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-051: the controller's side of health, hit reactions and death. PlayerHealth decides what happens; this part holds the pieces only the controller can do:
    /// a short hit stun (no jump, no turn, no melee, optionally no walking), the Staggered / Dead control modes (their root motion is forwarded by
    /// PlayerAnimatorDriver through <see cref="ApplyRootMotion"/>) and shrinking the capsule while the body lies on the floor.
    /// </summary>
    public sealed partial class PlayerController
    {
        float hitStunTimer;
        bool hitStunHoldsMovement;

        bool capsuleCollapsed;
        float capsuleHeight, capsuleRadius, capsuleBaseStep;
        Vector3 capsuleCenter;

        /// <summary>A light hit is playing: jump, turn-in-place and melee are held. Ends by itself.</summary>
        public bool InHitStun => hitStunTimer > 0f;
        /// <summary>The hit stun also holds the legs (a standing hit): input is ignored and the body decelerates to a stop.</summary>
        public bool MovementHeld => hitStunTimer > 0f && hitStunHoldsMovement;
        /// <summary>Heavy hit knockback is running (root motion, movement locked). PlayerHealth ends it.</summary>
        public bool IsStaggered => Mode == PlayerControlMode.Staggered;
        /// <summary>Dead: the death clip owns the body until PlayerHealth respawns it.</summary>
        public bool IsDead => Mode == PlayerControlMode.Dead;
        public bool CapsuleCollapsed => capsuleCollapsed;

        /// <summary>Starts (or extends) the hit stun. A turn-in-place in progress is cancelled. Cleared by Teleport and disable.</summary>
        public void BeginHitStun(float seconds, bool holdMovement)
        {
            if (seconds <= 0f) return;
            hitStunTimer = Mathf.Max(hitStunTimer, seconds);
            hitStunHoldsMovement |= holdMovement;
            jumpBufferTimer = 0f;
            if (turnPhase != 0) EndTurn(true);
            pendingTimer = 0f;
        }

        public void ClearHitStun()
        {
            hitStunTimer = 0f;
            hitStunHoldsMovement = false;
        }

        void TickHitStun()
        {
            if (hitStunTimer <= 0f) return;
            hitStunTimer -= Time.deltaTime;
            if (hitStunTimer <= 0f) ClearHitStun();
        }

        /// <summary>Turns the body to face a flat direction at once (a heavy hit faces the attacker so the knockback goes away from it).</summary>
        public void FaceDirection(Vector3 flatDirection)
        {
            flatDirection.y = 0f;
            if (flatDirection.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.LookRotation(flatDirection.normalized, Vector3.up);
        }

        /// <summary>
        /// While the body lies on the floor the upright capsule is replaced by the smallest legal one (a sphere-high capsule at the feet),
        /// so the dead player does not block doors, enemies or ledges with a standing capsule. Runtime only; the prefab is untouched.
        /// </summary>
        public void SetCapsuleCollapsed(bool collapsed)
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            if (collapsed == capsuleCollapsed || controller == null) return;
            if (collapsed)
            {
                capsuleHeight = controller.height; capsuleRadius = controller.radius; capsuleCenter = controller.center; capsuleBaseStep = baseStepOffset;
                float newHeight = controller.radius * 2f + 0.002f;
                Vector3 centre = capsuleCenter;
                centre.y = capsuleCenter.y - capsuleHeight * 0.5f + newHeight * 0.5f; // the soles stay where they are
                controller.height = newHeight;
                controller.center = centre;
                baseStepOffset = Mathf.Min(baseStepOffset, newHeight - 2f * controller.radius + 0.001f);
                controller.stepOffset = baseStepOffset;
            }
            else
            {
                controller.radius = capsuleRadius;
                controller.height = capsuleHeight;
                controller.center = capsuleCenter;
                baseStepOffset = capsuleBaseStep;
                controller.stepOffset = baseStepOffset;
            }
            capsuleCollapsed = collapsed;
        }
    }
}
