using UnityEngine;
using UnityEngine.Events;

namespace GameJam
{
    /// <summary>
    /// JAM-086 one stop on the ObjectiveRoute. Put it on an empty transform where the player must go. Reaching it (inside <see cref="Radius"/>) completes it.
    /// An interior point lies inside a temple interior (which sits far outside the map and is entered by teleport): put the real doorway here and the spot
    /// inside the interior on <see cref="InteriorProxy"/>. While the player is in an interior the HUD arrow follows the proxy; with no proxy it hides.
    /// </summary>
    [AddComponentMenu("GameJam/World/Objective Point")]
    public sealed class ObjectivePoint : MonoBehaviour
    {
        [Tooltip("Short text under the minimap, e.g. 'Reach the first temple'.")]
        [SerializeField] string label = "Go here";
        [Tooltip("Completes when the player is this close (3D metres).")]
        [SerializeField, Min(0.5f)] float radius = 8f;
        [Tooltip("This objective is reached inside a temple interior.")]
        [SerializeField] bool interior;
        [Tooltip("Interior only: the spot inside the interior. Followed (and used to complete) while the player is in an interior.")]
        [SerializeField] Transform interiorProxy;
        public UnityEvent Reached = new UnityEvent();

        public string Label => label;
        public float Radius => radius;
        public bool IsInterior => interior;
        public Transform InteriorProxy => interiorProxy;
        public Vector3 Position => transform.position;
    }
}
