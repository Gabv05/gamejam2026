using System.Collections.Generic;
using UnityEngine;

namespace GameJam
{
    /// <summary>Ground material classes shared by footstep audio and surface VFX (JAM-040 / JAM-044).</summary>
    public enum SurfaceType { Dirt, Path, Grass, Rock, Wood, Default }

    /// <summary>Optional override: put on a collider's object (or a parent) to force its <see cref="SurfaceType"/>.</summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceTag : MonoBehaviour
    {
        public SurfaceType surface = SurfaceType.Default;
    }

    /// <summary>
    /// Maps a ground raycast hit to a <see cref="SurfaceType"/>. Terrain: the dominant terrain layer at the hit point, mapped by layer name
    /// (path/trail -> Path, grass/moss -> Grass, rock/stone/cliff -> Rock, wood -> Wood, anything else Dirt). Other colliders: a <see cref="SurfaceTag"/>
    /// if present, else Rock for rock/stone/temple/ruin-named objects or meshes, Wood for wood-named, else Default.
    /// Per-terrain dominant-layer maps and per-collider results are cached; steady-state calls allocate nothing.
    /// Call <see cref="Prewarm"/> at load to build a terrain map outside gameplay (first lookup otherwise builds it, once).
    /// </summary>
    public static class SurfaceResolver
    {
        sealed class TerrainInfo
        {
            public byte[] dominant;
            public SurfaceType[] layerSurface;
            public int width, height;
            public Vector3 size;
        }

        static readonly Dictionary<TerrainData, TerrainInfo> terrains = new Dictionary<TerrainData, TerrainInfo>(4);
        static readonly Dictionary<Collider, SurfaceType> statics = new Dictionary<Collider, SurfaceType>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            terrains.Clear();
            statics.Clear();
        }

        public static SurfaceType Resolve(RaycastHit hit)
        {
            Collider col = hit.collider;
            if (col == null) return SurfaceType.Default;
            if (col is TerrainCollider tc && tc.terrainData != null) return ResolveTerrain(tc.terrainData, col.transform.position, hit.point);
            if (statics.TryGetValue(col, out SurfaceType cached)) return cached;
            SurfaceType result = ClassifyCollider(col);
            statics[col] = result;
            return result;
        }

        public static void Prewarm(Terrain terrain)
        {
            if (terrain != null && terrain.terrainData != null) GetInfo(terrain.terrainData);
        }

        public static SurfaceType FromLayerName(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return SurfaceType.Dirt;
            string n = layerName.ToLowerInvariant();
            if (n.Contains("path") || n.Contains("trail") || n.Contains("road")) return SurfaceType.Path;
            if (n.Contains("grass") || n.Contains("moss")) return SurfaceType.Grass;
            if (n.Contains("rock") || n.Contains("stone") || n.Contains("cliff")) return SurfaceType.Rock;
            if (n.Contains("wood")) return SurfaceType.Wood;
            return SurfaceType.Dirt;
        }

        static SurfaceType ClassifyCollider(Collider col)
        {
            SurfaceTag tag = col.GetComponentInParent<SurfaceTag>();
            if (tag != null) return tag.surface;
            SurfaceType byName = FromObjectName(col.name);
            if (byName != SurfaceType.Default) return byName;
            if (col is MeshCollider mc && mc.sharedMesh != null) byName = FromObjectName(mc.sharedMesh.name);
            if (byName != SurfaceType.Default) return byName;
            MeshFilter mf = col.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) byName = FromObjectName(mf.sharedMesh.name);
            if (byName != SurfaceType.Default) return byName;
            Transform parent = col.transform.parent;
            return parent != null ? FromObjectName(parent.name) : SurfaceType.Default;
        }

        static SurfaceType FromObjectName(string objectName)
        {
            if (string.IsNullOrEmpty(objectName)) return SurfaceType.Default;
            string n = objectName.ToLowerInvariant();
            if (n.Contains("rock") || n.Contains("stone") || n.Contains("boulder") || n.Contains("cliff") || n.Contains("temple") || n.Contains("ruin")) return SurfaceType.Rock;
            if (n.Contains("wood") || n.Contains("plank") || n.Contains("log")) return SurfaceType.Wood;
            return SurfaceType.Default;
        }

        static SurfaceType ResolveTerrain(TerrainData data, Vector3 terrainOrigin, Vector3 point)
        {
            TerrainInfo info = GetInfo(data);
            if (info == null || info.dominant == null || info.layerSurface.Length == 0) return SurfaceType.Dirt;
            float u = Mathf.Clamp01((point.x - terrainOrigin.x) / Mathf.Max(0.001f, info.size.x));
            float v = Mathf.Clamp01((point.z - terrainOrigin.z) / Mathf.Max(0.001f, info.size.z));
            int x = Mathf.Min(info.width - 1, (int)(u * info.width));
            int y = Mathf.Min(info.height - 1, (int)(v * info.height));
            int layer = info.dominant[y * info.width + x];
            return layer < info.layerSurface.Length ? info.layerSurface[layer] : SurfaceType.Dirt;
        }

        static TerrainInfo GetInfo(TerrainData data)
        {
            if (terrains.TryGetValue(data, out TerrainInfo info)) return info;
            info = new TerrainInfo { size = data.size, width = Mathf.Max(1, data.alphamapWidth), height = Mathf.Max(1, data.alphamapHeight) };
            TerrainLayer[] layers = data.terrainLayers;
            int count = layers != null ? layers.Length : 0;
            info.layerSurface = new SurfaceType[count];
            for (int i = 0; i < count; i++)
            {
                TerrainLayer l = layers[i];
                SurfaceType s = l != null ? FromLayerName(l.name) : SurfaceType.Dirt;
                if (s == SurfaceType.Dirt && l != null && l.diffuseTexture != null) s = FromLayerName(l.diffuseTexture.name);
                info.layerSurface[i] = s;
            }
            if (count > 0 && data.alphamapLayers > 0)
            {
                info.dominant = new byte[info.width * info.height];
                const int Rows = 32; // chunked so the temporary float[,,] stays small
                for (int y0 = 0; y0 < info.height; y0 += Rows)
                {
                    int rows = Mathf.Min(Rows, info.height - y0);
                    float[,,] a = data.GetAlphamaps(0, y0, info.width, rows);
                    int layerCount = a.GetLength(2);
                    for (int ry = 0; ry < rows; ry++)
                        for (int x = 0; x < info.width; x++)
                        {
                            int best = 0; float bestW = -1f;
                            for (int l = 0; l < layerCount; l++)
                                if (a[ry, x, l] > bestW) { bestW = a[ry, x, l]; best = l; }
                            info.dominant[(y0 + ry) * info.width + x] = (byte)best;
                        }
                }
            }
            terrains[data] = info;
            return info;
        }
    }
}
