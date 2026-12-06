using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-086 minimap data: the baked top-down texture and the world rectangle (x, z) it covers. Written by the editor menu GameJam/UI/Bake Minimap;
    /// the HUD only scrolls and rotates the texture. The texture is north-up: u = (x - minX) / width, v = (z - minZ) / depth, row 0 at minZ.
    /// </summary>
    [CreateAssetMenu(fileName = "MinimapConfig", menuName = "GameJam/Minimap Config")]
    public sealed class MinimapConfig : ScriptableObject
    {
        [Tooltip("Baked top-down map (north-up). Empty until the bake menu has run.")]
        public Texture2D texture;
        [Tooltip("World rectangle covered by the texture: minimum corner (x, z).")]
        public Vector2 worldMin = new Vector2(-500f, -500f);
        [Tooltip("World rectangle covered by the texture: maximum corner (x, z).")]
        public Vector2 worldMax = new Vector2(500f, 500f);
        [Tooltip("Bake resolution (square, pixels).")]
        public int bakeResolution = 2048;
        [Tooltip("Radius in metres of the area the minimap circle shows around the player.")]
        [Min(10f)] public float viewRadius = 70f;
        [Tooltip("Beyond this many metres outside the rectangle the player counts as inside an interior (map hidden, interior objectives used).")]
        [Min(0f)] public float interiorMargin = 60f;

        public Vector2 Size => worldMax - worldMin;

        /// <summary>World position to texture UV (0..1 inside the rectangle).</summary>
        public Vector2 WorldToUV(Vector3 world)
        {
            Vector2 s = Size;
            return new Vector2((world.x - worldMin.x) / Mathf.Max(0.0001f, s.x), (world.z - worldMin.y) / Mathf.Max(0.0001f, s.y));
        }

        /// <summary>True when the position is inside the rectangle grown by margin metres.</summary>
        public bool Contains(Vector3 world, float margin = 0f)
        {
            return world.x >= worldMin.x - margin && world.x <= worldMax.x + margin && world.z >= worldMin.y - margin && world.z <= worldMax.y + margin;
        }

        /// <summary>True while the player is far enough outside the map rectangle to be in an interior.</summary>
        public bool IsInterior(Vector3 world) => !Contains(world, interiorMargin);
    }
}
