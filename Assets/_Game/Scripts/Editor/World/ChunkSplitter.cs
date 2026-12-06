// Splits the placed rock, cliff and mountain content of Jungle_Map_Main into additive chunk scenes (owner: level designer; editor-only).
// Menu: World/Chunks/Split Jungle_Map_Main, World/Chunks/Restore Pre-Chunk Backup, World/Chunks/Report.
// Batch: Unity -batchmode -projectPath <root> -executeMethod GameJam.Editor.World.ChunkSplitter.Split -quit
// Terrain stays whole in the main scene (it is one 1 km tile; see the JAM-041 notes). Paths and spawn live in the main scene.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameJam.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.Editor.World
{
    public static class ChunkSplitter
    {
        public const string MainScene = "Assets/_Game/Scenes/Jungle_Map_Main.unity";
        public const string BackupScene = "Assets/_Game/Scenes/Backup/Jungle_Map_Main_PreChunks.unity";
        public const string ChunkDir = "Assets/_Game/Scenes/Jungle_Chunks";
        public const string ManifestPath = "Assets/_Game/Levels/Jungle/JungleChunkManifest.asset";

        // Tunables (metres). Mountains are the skyline: their radii follow the camera far clip.
        public static float RockCell = 125f, MountainCell = 250f;
        public static float RockLoad = 350f, RockUnload = 425f;
        public static float MountainLoad = 900f, MountainUnload = 1000f;
        public static Vector2 Origin = new Vector2(-500f, -500f);

        struct Unit { public GameObject go; public string layer; public string group; public int gx, gz; }

        static readonly (string path, string layer)[] Sources =
        {
            ("Environment/Rocks", "Rocks"),
            ("Environment/Mountains", "Mountains"),
        };

        [MenuItem("World/Chunks/Split Jungle_Map_Main")]
        public static void Split()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[ChunkSplitter] leave Play mode first"); return; }
            if (!File.Exists(BackupScene)) { Debug.LogError("[ChunkSplitter] no backup at " + BackupScene + "; refusing to split"); return; }
            var main = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);

            var units = new List<Unit>();
            foreach (var (path, layer) in Sources)
            {
                var root = GameObject.Find(path);
                if (root == null) continue;
                Collect(root.transform, layer, "", units);
            }
            if (units.Count == 0) { Debug.LogWarning("[ChunkSplitter] nothing to split (already split?)"); return; }

            var containers = new HashSet<Transform>();
            foreach (var u in units) for (var t = u.go.transform.parent; t != null; t = t.parent) containers.Add(t);
            // deepest first so a parent is tested after its children are removed
            var ordered = containers.OrderByDescending(t => { int d = 0; for (var x = t; x != null; x = x.parent) d++; return d; }).ToList();
            containers = null;

            float rockCell = RockCell, mountCell = MountainCell;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                float cell = u.layer == "Mountains" ? mountCell : rockCell;
                Vector3 p = u.go.transform.position;
                u.gx = Mathf.FloorToInt((p.x - Origin.x) / cell);
                u.gz = Mathf.FloorToInt((p.z - Origin.y) / cell);
                units[i] = u;
            }

            Directory.CreateDirectory(ChunkDir);
            var entries = new List<ChunkManifest.Entry>();
            foreach (var g in units.GroupBy(u => (u.layer, u.gx, u.gz)).OrderBy(g => g.Key.layer).ThenBy(g => g.Key.gx).ThenBy(g => g.Key.gz))
            {
                string name = $"Jungle_Chunk_{g.Key.layer}_{g.Key.gx}_{g.Key.gz}";
                string scenePath = $"{ChunkDir}/{name}.unity";
                var cs = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                var root = new GameObject(name);
                SceneManager.MoveGameObjectToScene(root, cs);
                var groups = new Dictionary<string, Transform>();
                foreach (var u in g)
                {
                    Transform parent = Group(root.transform, u.group, groups);
                    u.go.transform.SetParent(null, true);
                    SceneManager.MoveGameObjectToScene(u.go, cs);
                    u.go.transform.SetParent(parent, true);
                }
                var b = Bounds(root);
                EditorSceneManager.SaveScene(cs, scenePath);
                EditorSceneManager.CloseScene(cs, true);
                bool mount = g.Key.layer == "Mountains";
                entries.Add(new ChunkManifest.Entry
                {
                    scenePath = scenePath, layer = g.Key.layer, gx = g.Key.gx, gz = g.Key.gz,
                    boundsCenter = b.center, boundsExtents = b.extents,
                    loadRadius = mount ? MountainLoad : RockLoad, unloadRadius = mount ? MountainUnload : RockUnload,
                    alwaysLoaded = false, objectCount = g.Count(),
                });
            }

            // Remove only the containers that held moved units and are now empty; marker objects (Trailhead, Summit...) stay.
            foreach (var c in ordered) if (c != null && c.childCount == 0 && c.GetComponents<Component>().Length == 1) Object.DestroyImmediate(c.gameObject);

            var manifest = AssetDatabase.LoadAssetAtPath<ChunkManifest>(ManifestPath);
            if (manifest == null) { Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)); manifest = ScriptableObject.CreateInstance<ChunkManifest>(); AssetDatabase.CreateAsset(manifest, ManifestPath); }
            manifest.rockCellSize = rockCell; manifest.mountainCellSize = mountCell; manifest.gridOrigin = Origin; manifest.chunks = entries.ToArray();
            EditorUtility.SetDirty(manifest);

            var host = GameObject.Find("WorldStreaming");
            if (host == null) host = new GameObject("WorldStreaming");
            var streamer = host.GetComponent<ChunkStreamer>() ?? host.AddComponent<ChunkStreamer>();
            var so = new SerializedObject(streamer); so.FindProperty("manifest").objectReferenceValue = manifest; so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(main);
            EditorSceneManager.SaveScene(main);
            AssetDatabase.SaveAssets();
            RegisterBuildScenes(entries.Select(e => e.scenePath));
            Debug.Log($"[ChunkSplitter] moved {units.Count} objects into {entries.Count} chunk scenes");
        }

        static void Collect(Transform t, string layer, string group, List<Unit> units)
        {
            foreach (Transform c in t)
            {
                bool unit = c.GetComponent<LODGroup>() != null || c.GetComponent<Renderer>() != null || c.GetComponent<Collider>() != null;
                if (unit) units.Add(new Unit { go = c.gameObject, layer = layer, group = group });
                else Collect(c, layer, group.Length == 0 ? c.name : group + "/" + c.name, units);
            }
        }

        static Transform Group(Transform root, string path, Dictionary<string, Transform> cache)
        {
            if (string.IsNullOrEmpty(path)) return root;
            if (cache.TryGetValue(path, out var t)) return t;
            Transform parent = root; string acc = "";
            foreach (var part in path.Split('/'))
            {
                acc = acc.Length == 0 ? part : acc + "/" + part;
                if (!cache.TryGetValue(acc, out var n))
                {
                    var go = new GameObject(part); go.transform.SetParent(parent, false); n = go.transform; cache[acc] = n;
                }
                parent = n;
            }
            return parent;
        }

        static Bounds Bounds(GameObject root)
        {
            bool has = false; Bounds b = default;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds); }
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) { if (!has) { b = c.bounds; has = true; } else b.Encapsulate(c.bounds); }
            return b;
        }

        public static void RegisterBuildScenes(IEnumerable<string> chunkScenes)
        {
            var list = EditorBuildSettings.scenes.Where(s => !s.path.StartsWith(ChunkDir)).ToList();
            foreach (var p in chunkScenes) list.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        [MenuItem("World/Chunks/Restore Pre-Chunk Backup")]
        public static void Restore()
        {
            if (EditorApplication.isPlaying) return;
            EditorSceneManager.OpenScene(BackupScene, OpenSceneMode.Single); // leave the target before overwriting it
            File.Copy(BackupScene, MainScene, true);
            AssetDatabase.ImportAsset(MainScene, ImportAssetOptions.ForceUpdate);
            if (Directory.Exists(ChunkDir)) AssetDatabase.DeleteAsset(ChunkDir);
            var m = AssetDatabase.LoadAssetAtPath<ChunkManifest>(ManifestPath); if (m != null) { m.chunks = new ChunkManifest.Entry[0]; EditorUtility.SetDirty(m); }
            RegisterBuildScenes(new string[0]);
            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            Debug.Log("[ChunkSplitter] restored " + MainScene + " from backup");
        }

        [MenuItem("World/Chunks/Report")]
        public static void Report()
        {
            var m = AssetDatabase.LoadAssetAtPath<ChunkManifest>(ManifestPath);
            if (m == null) { Debug.Log("[ChunkSplitter] no manifest"); return; }
            Debug.Log($"[ChunkSplitter] {m.chunks.Length} chunks, {m.chunks.Sum(c => c.objectCount)} objects: " + string.Join(", ", m.chunks.GroupBy(c => c.layer).Select(g => g.Key + " " + g.Count() + " (max " + g.Max(c => c.objectCount) + " objects)")));
        }
    }
}
