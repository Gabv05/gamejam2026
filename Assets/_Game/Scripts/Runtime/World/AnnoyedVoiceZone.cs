using System.Collections.Generic;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Trigger volume that allows the player's annoyed voice lines (long-fall "Ugh", water or gap splash) while she is inside it.
    /// Outside every zone those lines are silent (default off everywhere). Lewis decides where zones go; none are placed by code.
    /// Add to a GameObject with a convex Collider (Reset adds a trigger box). Containment is a point test against the collider, so no physics events are needed.
    /// A hazard can also force its own line on (WaterHazard.forceAnnoyedLine).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AnnoyedVoiceZone : MonoBehaviour
    {
        static readonly List<AnnoyedVoiceZone> Active = new List<AnnoyedVoiceZone>();

        [SerializeField] Collider volume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        void Reset()
        {
            if (GetComponent<Collider>() == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(10f, 6f, 10f);
                box.isTrigger = true;
            }
            volume = GetComponent<Collider>();
        }

        void OnEnable()
        {
            if (volume == null) volume = GetComponent<Collider>();
            if (volume == null) { Debug.LogWarning($"{nameof(AnnoyedVoiceZone)} on '{name}' needs a Collider.", this); return; }
            if (!Active.Contains(this)) Active.Add(this);
        }

        void OnDisable() => Active.Remove(this);

        /// <summary>True when the point lies inside any enabled zone.</summary>
        public static bool IsAllowedAt(Vector3 point)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                AnnoyedVoiceZone z = Active[i];
                if (z == null || z.volume == null) { Active.RemoveAt(i); continue; }
                if (!z.volume.enabled || !z.gameObject.activeInHierarchy) continue;
                if ((z.volume.ClosestPoint(point) - point).sqrMagnitude < 1e-6f) return true;
            }
            return false;
        }
    }
}
