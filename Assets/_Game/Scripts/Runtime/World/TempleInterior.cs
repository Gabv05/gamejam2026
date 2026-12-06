using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Root of a temple interior (TEMPLE-INT-001). Remembers where the player came in, so one interior can serve several exterior temples
    /// (the four SM_JungleTemple2 copies share the Medium interior) and its exits send her back out of the temple she entered.
    /// Set by the entrance <see cref="TempleTeleporter"/>; read by exits with Return To Entrance ticked.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/World/Temple Interior")]
    public sealed class TempleInterior : MonoBehaviour
    {
        [Tooltip("Used by exits until an entrance has been used this session.")]
        [SerializeField] Transform defaultReturn;

        Transform lastReturn;

        /// <summary>Where exits send the player: the last entrance's return point, else the default.</summary>
        public Transform ReturnPoint => lastReturn != null ? lastReturn : defaultReturn;

        public Transform DefaultReturn { get => defaultReturn; set => defaultReturn = value; }

        public void SetEntrance(Transform returnPoint) { if (returnPoint != null) lastReturn = returnPoint; }
    }
}
