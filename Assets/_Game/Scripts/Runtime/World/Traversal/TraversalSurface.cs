using System;
using UnityEngine;

namespace GameJam.World
{
    /// <summary>Traversal moves a surface can refuse.</summary>
    [Flags]
    public enum TraversalMoves { None = 0, Ledge = 1, WallRun = 2, Vault = 4, ClimbUp = 8, All = Ledge | WallRun | Vault | ClimbUp }

    /// <summary>
    /// Designer opt-out for the player's traversal moves (JAM-053). Every collider counts as climbable, wall-runnable and vaultable by default,
    /// so this component only ever REMOVES moves: put it on a rock (or any ancestor of its colliders, e.g. a chunk root) and tick the moves it refuses.
    /// The probes in <see cref="TraversalProbe"/> and the player modules skip refused colliders, as if they were not a wall or ledge at all (they still block movement).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/World/Traversal Surface")]
    public sealed class TraversalSurface : MonoBehaviour
    {
        [Tooltip("Moves this object and its children refuse. Ledge: no grab/hang/climb on its lip. WallRun: no run along its face. Vault: no vault over it. ClimbUp: the lip can be grabbed and hung from but not climbed (JAM-075).")]
        [SerializeField] TraversalMoves refuse = TraversalMoves.None;

        public TraversalMoves Refuse => refuse;

        /// <summary>True when <paramref name="collider"/> has no refusing TraversalSurface above it for <paramref name="move"/>.</summary>
        public static bool Allows(Collider collider, TraversalMoves move)
        {
            if (collider == null) return false;
            if (move == TraversalMoves.None) return true;
            TraversalSurface surface = collider.GetComponentInParent<TraversalSurface>();
            return surface == null || (surface.refuse & move) == 0;
        }
    }
}
