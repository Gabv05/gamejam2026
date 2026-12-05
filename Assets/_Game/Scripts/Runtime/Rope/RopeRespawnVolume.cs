using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Trigger volume that returns the player to a respawn point (pit under a rope course) after the player has been inside it for
    /// <see cref="delaySeconds"/> (so a fall can still land and roll first). Uses PlayerController.Teleport, which clears the swing,
    /// the momentum store and the animator triggers. Greybox support for JAM-021/023; no statics.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class RopeRespawnVolume : MonoBehaviour
    {
        [SerializeField] Transform respawnPoint;
        [Tooltip("Seconds the player must stay inside before the respawn.")]
        [SerializeField, Min(0f)] float delaySeconds = 1.5f;

        PlayerController inside;
        float insideTime;

        void Reset()
        {
            var c = GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
        }

        void OnDisable() { inside = null; insideTime = 0f; }

        void OnTriggerEnter(Collider other)
        {
            if (other.TryGetComponent(out PlayerController player)) { inside = player; insideTime = 0f; }
        }

        void OnTriggerExit(Collider other)
        {
            if (inside != null && other.gameObject == inside.gameObject) { inside = null; insideTime = 0f; }
        }

        void Update()
        {
            if (inside == null || respawnPoint == null) return;
            insideTime += Time.deltaTime;
            if (insideTime < delaySeconds) return;
            PlayerController player = inside;
            inside = null;
            insideTime = 0f;
            player.Teleport(respawnPoint.position, respawnPoint.eulerAngles.y);
        }
    }
}
