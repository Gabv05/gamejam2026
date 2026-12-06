using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Course checkpoint (JAM-059). A trigger volume: when the player enters, this becomes her active respawn point (PlayerHealth.SetCheckpoint), used by
    /// WaterHazard, gap falls and the death respawn. The respawn pose is <see cref="respawnPoint"/> (else this transform: position and yaw), dropped onto the
    /// ground below it when <see cref="snapToGround"/> is on. The last checkpoint entered wins. No statics; the active point lives on the player's PlayerHealth.
    /// Defaults make it work as soon as it is added to a transform (Reset adds a trigger box, see also World/Course/Wire Hazards And Checkpoints).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Checkpoint : MonoBehaviour
    {
        [Tooltip("Where she stands after a respawn (position and facing). Empty: this transform.")]
        [SerializeField] Transform respawnPoint;
        [Tooltip("Drop the respawn position onto the ground below it (raycast down up to 6 m) so a transform placed in mid-air still respawns on the floor.")]
        [SerializeField] bool snapToGround = true;
        [Tooltip("Metres above the ground to respawn (so she is not placed inside it).")]
        [SerializeField, Min(0f)] float groundOffset = 0.05f;
        [Tooltip("Ignore the trigger when this checkpoint is already the active one (no repeated events).")]
        [SerializeField] bool ignoreWhenActive = true;

        /// <summary>Raised when she enters and this becomes the active checkpoint.</summary>
        public event Action<Checkpoint, PlayerHealth> Reached;
        /// <summary>Times this checkpoint became active this session (debug and tests).</summary>
        public int ReachedCount { get; private set; }

        public Transform RespawnPoint => respawnPoint != null ? respawnPoint : transform;

        void Reset()
        {
            Collider c = GetComponent<Collider>();
            if (c == null)
            {
                var box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(4f, 3f, 4f);
                box.center = new Vector3(0f, 1.5f, 0f);
                c = box;
            }
            c.isTrigger = true;
        }

        void OnDisable() => Reached = null;

        /// <summary>The pose she respawns at (ground-snapped when enabled).</summary>
        public void GetRespawnPose(out Vector3 position, out float yawDegrees)
        {
            Transform t = RespawnPoint;
            position = t.position;
            yawDegrees = t.eulerAngles.y;
            if (snapToGround && Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point + Vector3.up * groundOffset;
        }

        void OnTriggerEnter(Collider other)
        {
            PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
            if (health == null) return;
            Activate(health);
        }

        /// <summary>Makes this the player's active respawn point now (also callable from tests and cutscenes).</summary>
        public void Activate(PlayerHealth health)
        {
            if (health == null) return;
            GetRespawnPose(out Vector3 position, out float yaw);
            if (ignoreWhenActive && health.HasCheckpoint && (health.CheckpointPosition - position).sqrMagnitude < 0.0001f) return;
            health.SetCheckpoint(position, yaw);
            ReachedCount++;
            Reached?.Invoke(this, health);
        }

        void OnDrawGizmos()
        {
            Transform t = RespawnPoint;
            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.9f);
            Gizmos.DrawWireSphere(t.position + Vector3.up * 0.1f, 0.25f);
            Gizmos.DrawLine(t.position, t.position + t.forward * 0.8f);
            Gizmos.DrawLine(t.position + Vector3.up * 0.1f, t.position + Vector3.up * 1.6f);
        }
    }
}
