using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Temple doorway teleport (TEMPLE-INT-001). A trigger volume: when the player walks in, she is moved to <see cref="Destination"/>
    /// (position dropped onto the floor below it, yaw from its forward) through PlayerController.Teleport, so every module, the rope and the
    /// camera are cleared and warped exactly like a respawn. Optionally the destination becomes her checkpoint, so a fall inside a temple
    /// respawns her inside it. A short shared cooldown stops her bouncing between two doors if a destination ever sits inside another trigger.
    /// Used by the map entrances (outside -> interior SPAWN) and the interior exits (EXIT / EXIT_BACK -> outside RETURN point).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/World/Temple Teleporter")]
    public sealed class TempleTeleporter : MonoBehaviour
    {
        [Tooltip("Where she arrives (position and facing: the transform's forward, flattened).")]
        [SerializeField] Transform destination;
        [Tooltip("Make the arrival point her active respawn point.")]
        [SerializeField] bool setCheckpoint = true;
        [Tooltip("Drop the arrival position onto the floor below it (raycast down up to 6 m).")]
        [SerializeField] bool snapToGround = true;
        [Tooltip("Entrance only: the point outside this temple that the interior's exits send her back to.")]
        [SerializeField] Transform returnPoint;
        [Tooltip("Exit only: go to the return point of the entrance she came in by (TempleInterior above this object); Destination is the fallback.")]
        [SerializeField] bool returnToEntrance;
        [Tooltip("Seconds after any temple teleport before another one can fire.")]
        [SerializeField, Min(0f)] float cooldown = 0.75f;

        static float lastTeleportTime = -100f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => lastTeleportTime = -100f; // Enter Play Mode without domain reload keeps statics

        /// <summary>Raised after the player has been moved.</summary>
        public event Action<TempleTeleporter, PlayerController> Teleported;

        public Transform Destination { get => destination; set => destination = value; }
        public Transform ReturnPoint { get => returnPoint; set => returnPoint = value; }
        public bool ReturnToEntrance { get => returnToEntrance; set => returnToEntrance = value; }

        /// <summary>Where this teleporter sends her right now.</summary>
        public Transform Target
        {
            get
            {
                if (returnToEntrance)
                {
                    TempleInterior interior = GetComponentInParent<TempleInterior>();
                    if (interior != null && interior.ReturnPoint != null) return interior.ReturnPoint;
                }
                return destination;
            }
        }

        void Reset()
        {
            Collider c = GetComponent<Collider>();
            if (c == null)
            {
                var box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(4f, 3f, 1.5f);
                box.center = new Vector3(0f, 1.5f, 0f);
                c = box;
            }
            c.isTrigger = true;
        }

        void OnDisable() => Teleported = null;

        void OnTriggerEnter(Collider other)
        {
            if (Target == null) return;
            PlayerController controller = other.GetComponentInParent<PlayerController>();
            if (controller == null) return;
            PlayerHealth health = controller.GetComponent<PlayerHealth>();
            if (health != null && health.IsDead) return;
            if (Time.time - lastTeleportTime < cooldown) return;
            Send(controller, health);
        }

        /// <summary>The pose she arrives at.</summary>
        public void GetArrivalPose(out Vector3 position, out float yawDegrees)
        {
            Transform target = Target;
            position = target.position;
            Vector3 forward = target.forward; forward.y = 0f;
            yawDegrees = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward).eulerAngles.y : target.eulerAngles.y;
            if (snapToGround && Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point + Vector3.up * 0.05f;
        }

        /// <summary>Moves the player now (also callable from debug tools).</summary>
        public void Send(PlayerController controller, PlayerHealth health)
        {
            Transform target = Target;
            if (controller == null || target == null) return;
            if (returnPoint != null)
            {
                TempleInterior interior = target.GetComponentInParent<TempleInterior>();
                if (interior != null) interior.SetEntrance(returnPoint);
            }
            GetArrivalPose(out Vector3 position, out float yaw);
            lastTeleportTime = Time.time;
            controller.Teleport(position, yaw);
            if (setCheckpoint && health != null) health.SetCheckpoint(position, yaw);
            Teleported?.Invoke(this, controller);
        }

        void OnDrawGizmos()
        {
            Transform target = Target;
            if (target == null) return;
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.9f);
            Gizmos.DrawLine(transform.position, target.position);
            Gizmos.DrawWireSphere(target.position + Vector3.up * 0.1f, 0.3f);
            Gizmos.DrawLine(target.position + Vector3.up * 0.1f, target.position + Vector3.up * 0.1f + target.forward);
        }
    }
}
