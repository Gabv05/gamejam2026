using System;
using UnityEngine;

namespace GameJam.World
{
    /// <summary>
    /// Data for the additive chunk scenes of a streamed level. Written by the editor tool World/Chunks/Split Jungle_Map_Main; read by <see cref="ChunkStreamer"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "GameJam/World/Chunk Manifest", fileName = "ChunkManifest")]
    public sealed class ChunkManifest : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string scenePath;
            public string layer;          // "Rocks" or "Mountains": layers have their own radii
            public int gx, gz;            // grid cell indices on that layer
            public Vector3 boundsCenter;  // world-space bounds of the chunk's renderers and colliders
            public Vector3 boundsExtents;
            public float loadRadius;      // load when the horizontal distance from the target to the bounds is below this
            public float unloadRadius;    // unload when above this (hysteresis: larger than loadRadius)
            public bool alwaysLoaded;     // gameplay-critical: never unloaded
            public int objectCount;
        }

        public float rockCellSize = 125f;
        public float mountainCellSize = 250f;
        public Vector2 gridOrigin = new Vector2(-500f, -500f);
        public int neighbourRing = 1;      // the target's cell plus this many rings are kept loaded
        public Entry[] chunks = Array.Empty<Entry>();
    }
}
