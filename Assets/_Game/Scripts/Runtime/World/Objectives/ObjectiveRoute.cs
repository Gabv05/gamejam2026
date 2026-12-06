using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace GameJam
{
    /// <summary>
    /// JAM-086 ordered objectives for the scene (one per scene). The current objective completes when the player gets within its radius (a distance poll every
    /// 0.1 s, no trigger colliders, so teleports and respawns cannot strand it) or when <see cref="Complete"/> is called (hook it to a UnityEvent: an encounter's
    /// Cleared, a shrine unlock, GolemBridgeSequence.BridgeCompleted). Progress only moves forward and lives on this instance, so a scene load starts again at the first point.
    /// GameUI shows the arrow, the marker and the label. Leave <see cref="mapConfig"/> empty: GameUI supplies it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/World/Objective Route")]
    public sealed class ObjectiveRoute : MonoBehaviour
    {
        [Tooltip("In order. The first one is active at scene start.")]
        [SerializeField] List<ObjectivePoint> points = new List<ObjectivePoint>();
        [Tooltip("Optional. Tells the route where the map ends so it can tell when the player is inside an interior. GameUI fills it when empty.")]
        [SerializeField] MinimapConfig mapConfig;
        public UnityEvent RouteFinished = new UnityEvent();

        /// <summary>The live route (null when none is enabled).</summary>
        public static ObjectiveRoute Current { get; private set; }
        /// <summary>Raised with the new index when the current objective changes (index == Count when finished).</summary>
        public event Action<int> ObjectiveChanged;

        public int Index { get; private set; }
        public int Count => points.Count;
        public bool IsFinished => Index >= points.Count;
        public ObjectivePoint CurrentPoint => IsFinished ? null : points[Index];
        public MinimapConfig MapConfig { get => mapConfig; set { if (mapConfig == null) mapConfig = value; } }

        PlayerController player;
        float pollTimer, findTimer;

        void OnEnable() { Current = this; }
        void OnDisable() { if (Current == this) Current = null; }

        void Update()
        {
            if (IsFinished) return;
            if (CurrentPoint == null) { Complete(); return; } // skip an empty slot
            pollTimer -= Time.deltaTime;
            if (pollTimer > 0f) return;
            pollTimer = 0.1f;
            if (player == null)
            {
                findTimer -= 0.1f;
                if (findTimer > 0f) return;
                findTimer = 0.5f;
                player = FindFirstObjectByType<PlayerController>();
                if (player == null) return;
            }
            Poll(player.transform.position);
        }

        /// <summary>Completes the current objective when the player position is inside its radius. Returns true when it advanced.</summary>
        public bool Poll(Vector3 playerPosition)
        {
            if (!TryGetTarget(playerPosition, out Vector3 target)) return false;
            ObjectivePoint p = CurrentPoint;
            // An interior objective with a proxy completes only near the proxy inside the interior; outside, the arrow points at the entrance and nothing completes.
            if (p.IsInterior && p.InteriorProxy != null && !InInterior(playerPosition)) return false;
            if (Vector3.Distance(playerPosition, target) > p.Radius) return false;
            Complete();
            return true;
        }

        /// <summary>Completes the current objective (UnityEvent friendly). Does nothing once the route is finished.</summary>
        public void Complete()
        {
            if (IsFinished) return;
            ObjectivePoint done = points[Index];
            Index++;
            if (done != null) done.Reached.Invoke();
            ObjectiveChanged?.Invoke(Index);
            if (IsFinished) RouteFinished.Invoke();
        }

        /// <summary>True when the position is inside an interior (far outside the map rectangle).</summary>
        public bool InInterior(Vector3 playerPosition) => mapConfig != null && mapConfig.IsInterior(playerPosition);

        /// <summary>
        /// Where the arrow and distance should point for a player at this position. False when finished, or when she is in an interior and the
        /// current objective has no interior proxy (the arrow then hides). Outside interiors it is the point's own transform.
        /// </summary>
        public bool TryGetTarget(Vector3 playerPosition, out Vector3 target)
        {
            target = default;
            ObjectivePoint p = CurrentPoint;
            if (p == null) return false;
            if (InInterior(playerPosition))
            {
                if (!p.IsInterior || p.InteriorProxy == null) return false;
                target = p.InteriorProxy.position;
                return true;
            }
            target = p.Position;
            return true;
        }
    }
}
