using System.Text;
using UnityEditor;
using UnityEngine;
using GameJam.World;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-087 (v1, deadline cut): builds Prefabs/Course/ParkourAscent.prefab. Prefab origin = entry on the ground, +Z into the mountain, footprint x +-25, z -1..42.5, exit lip y 40 at the back edge.
    /// v1 route: 12 stacked terraces (3.33 m rise each) climbed by jump + ledge grab + climb-up, rest checkpoints, AnnoyedVoiceZone, fall volumes at the foot and on both flanks.
    /// Shimmy / rope / wall-run sections are NOT in v1. Menu World/Course/Rebuild Parkour Ascent. Touches only the prefab and its own assets.
    /// </summary>
    public static class ParkourAscentBuilder
    {
        const string PrefabPath = "Assets/_Game/Prefabs/Course/ParkourAscent.prefab";
        const int Steps = 12;
        const float Rise = 40f / Steps, Depth = 3.2f, Z0 = 1.5f;

        [MenuItem("World/Course/Rebuild Parkour Ascent")]
        public static void Menu() => Debug.Log(Build());

        public static string Build(string path = null)
        {
            var temple = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/M_JungleTemple.mat");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BK/PureNature_Jungle/Models/Cliff/Textures/Materials/JungleCliff.mat") ?? temple;
            meshAsset = null; System.IO.Directory.CreateDirectory("Assets/_Game/Art/Environment/ParkourAscent"); AssetDatabase.DeleteAsset(MeshPath);
            var root = new GameObject("ParkourAscent");
            var gp = Child(root.transform, "Gameplay");
            var log = new StringBuilder();
            const TraversalMoves NoRun = TraversalMoves.Ledge | TraversalMoves.Vault | TraversalMoves.ClimbUp; // wall face: runnable only
            const TraversalMoves Plat = TraversalMoves.WallRun | TraversalMoves.Vault;                          // platform: ledge grab + climb allowed
            // apron (entry), top y 0
            Box(gp, "Apron", new Vector3(-6, -3, -1), new Vector3(6, 0, Z0), mat, TraversalMoves.All);
            Checkpoint(gp, "Checkpoint_0", new Vector3(0, 0, 0));
            Hazard(gp, "Hazard_Foot", new Vector3(-25, -6, -1), new Vector3(25, -0.2f, Z0));
            // T1 (y 3.5), the take-off for the chimney
            // warm-up jump gap (3.5 m, x -5 .. -1.5): pad A is climbed from the apron, pad B (front face refuses every move) is reached only by the jump
            Box(gp, "T1A_C", new Vector3(-8, -3, 1.5f), new Vector3(-5, 3.5f, 3.7f), mat, Plat);
            Box(gp, "T1A_L", new Vector3(-25, -3, 1.5f), new Vector3(-8, 3.5f, 3.7f), mat, TraversalMoves.All);
            Box(gp, "T1B", new Vector3(-1.5f, -3, 1.5f), new Vector3(25, 3.5f, 3.7f), mat, TraversalMoves.All);
            Box(gp, "Gap_Floor", new Vector3(-5, -3, 1.5f), new Vector3(-1.5f, 0, 3.7f), mat, TraversalMoves.All);
            Hazard(gp, "Hazard_Gap", new Vector3(-5, 0, 1.5f), new Vector3(-1.5f, 2.5f, 3.7f));
            Checkpoint(gp, "Checkpoint_T1A", new Vector3(-6.5f, 3.5f, 2.6f));
            // ---- wall-run chimney z 3.7..14: faces x -1.5 / +1.5, 3 m apart. Run 1 on Wa, wall jump, run 2 on Wb, ledge grab onto the pier P1 (y 7)
            const float cz0 = 3.7f, cz1 = 14f;
            Box(gp, "Chimney_Floor", new Vector3(-25, -1, cz0), new Vector3(25, 1.5f, cz1), mat, TraversalMoves.All);
            Box(gp, "Wall_A", new Vector3(-25, 1.5f, cz0), new Vector3(-1.5f, 11.5f, cz1), mat, NoRun);
            Box(gp, "Wall_B", new Vector3(1.5f, 1.5f, cz0), new Vector3(25, 11.5f, cz1), mat, NoRun);
            Hazard(gp, "Hazard_Chimney", new Vector3(-25, 1.5f, cz0), new Vector3(25, 3f, cz1));
            Stair(gp, "P1", 8.0f, cz1, cz1 + 1.8f, mat, Plat);
            Checkpoint(gp, "Checkpoint_P1", new Vector3(0, 8f, cz1 + 0.9f));
            Stair(gp, "T2", 11f, cz1 + 1.8f, cz1 + 3.6f, mat, Plat);
            float tz1 = cz1 + 5.8f; // T3 (y 14) ends here
            Stair(gp, "T3", 15f, cz1 + 3.6f, tz1, mat, Plat);
            Checkpoint(gp, "Checkpoint_T3", new Vector3(0, 15f, tz1 - 1.1f));
            // ---- rope stacking over a pit: A,B swing (rising 2 m, 6.5 m apart), C swings and climbs onto E
            float[] rz = { tz1 + 1.5f, tz1 + 8f, tz1 + 14.5f };
            float[] ay = { 24f, 26f, 28f };
            float eZ0 = rz[2] + 1.5f, eZ1 = eZ0 + 1.5f, eY = 27f;
            Box(gp, "Pit_Bed", new Vector3(-25, 0.5f, tz1), new Vector3(25, 3f, eZ0), mat, TraversalMoves.All);
            Box(gp, "Pit_WallL", new Vector3(-25, 3f, tz1), new Vector3(-22.5f, 42f, eZ0), mat, TraversalMoves.All);
            Box(gp, "Pit_WallR", new Vector3(22.5f, 3f, tz1), new Vector3(25, 42f, eZ0), mat, TraversalMoves.All);
            Hazard(gp, "Hazard_Pit", new Vector3(-22.5f, 3f, tz1), new Vector3(22.5f, 9f, eZ0));
            var ropePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Rope/Rope.prefab");
            for (int i = 0; i < 3; i++)
            {
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube); beam.name = $"RopeBeam_{(char)('A' + i)}"; beam.transform.SetParent(gp.transform, false);
                beam.transform.localPosition = new Vector3(0, ay[i] + 0.4f, rz[i]); beam.transform.localScale = new Vector3(14f, 0.8f, 0.8f);
                Object.DestroyImmediate(beam.GetComponent<BoxCollider>()); if (mat != null) beam.GetComponent<MeshRenderer>().sharedMaterial = mat;
                var rope = (GameObject)PrefabUtility.InstantiatePrefab(ropePf, gp.transform); rope.name = $"Rope_{(char)('A' + i)}";
                rope.transform.localPosition = new Vector3(0, ay[i], rz[i]);
                var rso = new SerializedObject(rope.GetComponent<RopeAnchor>());
                rso.FindProperty("length").floatValue = 9f; rso.FindProperty("climbable").boolValue = i == 2; rso.FindProperty("swingable").boolValue = true;
                if (i == 2) rso.FindProperty("topOutDirection").vector3Value = Vector3.forward;
                rso.ApplyModifiedPropertiesWithoutUndo();
            }
            Stair(gp, "E", eY, eZ0, eZ1, mat, Plat);
            Checkpoint(gp, "Checkpoint_E", new Vector3(0, eY, eZ0 + 0.75f));
            // ---- shimmy traverse (TR_CliffLedge modules, proven arrangement heading +x): climb Step1 (y 31.5, left end only), jump-grab the lip at y 36.5,
            // shimmy hang-only along the straights from x -6 to the ClimbOut at x +6, climb out onto the back mass (y 40). Face at z 39.
            const float fz = 39f, lipY = 36.5f;
            Box(gp, "Step1_Left", new Vector3(-25, -3, eZ1), new Vector3(-5f, 31.5f, fz), mat, Plat);
            Box(gp, "Step1_Under", new Vector3(-5f, 20f, eZ1), new Vector3(25, 25f, fz), mat, TraversalMoves.All);
            Hazard(gp, "Hazard_Shimmy", new Vector3(-5f, 25f, eZ1), new Vector3(25, 31f, fz));
            Checkpoint(gp, "Checkpoint_Step1", new Vector3(-6.5f, 31.5f, eZ1 + 0.9f));
            string[] mods = { "TR_CliffLedge_Straight_A", "TR_CliffLedge_Straight_B", "TR_CliffLedge_Straight_A", "TR_CliffLedge_ClimbOut" };
            for (int i = 0; i < 4; i++)
            {
                var mp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/TutorialRocks/" + mods[i] + ".prefab");
                var m = (GameObject)PrefabUtility.InstantiatePrefab(mp, gp.transform); m.name = "Shimmy_" + i + "_" + mods[i];
                m.transform.localPosition = new Vector3(-6f + 4f * i, lipY, fz); m.transform.localRotation = Quaternion.identity;
            }
            Box(gp, "BackMass", new Vector3(-25, 26f, fz + 1.8f), new Vector3(25, 40f, 42.5f), mat, Plat);
            Checkpoint(gp, "Checkpoint_Exit", new Vector3(0, 40f, 41.5f));
            log.Append($"tz1={tz1} rz={rz[0]},{rz[1]},{rz[2]} eZ0={eZ0} eZ1={eZ1} lastStepZ0={eZ1 + 3f}");
            // ---- visual-only rock dressing (BK boulders / cliff pieces, colliders disabled): on wall tops, the chimney floor and the pit bed, out of reach of the route
            var dress = Child(root.transform, "Dressing");
            var rd = "Assets/_Game/Art/Environment/RockLOD/";
            (string prefab, Vector3 pos, float yaw, float scale)[] rocks = {
                ("JungleCliff_0_LODNear", new Vector3(-5.5f, 11.5f, 7f), 20, 1.3f), ("JungleCliff_2_LODNear", new Vector3(5.5f, 11.5f, 10f), 160, 1.2f),
                ("JungleBoulder_1_LODNear", new Vector3(-4f, 11.5f, 12.5f), 40, 2.2f), ("JungleBoulder_2_LODNear", new Vector3(4f, 11.5f, 5f), 200, 2.0f),
                ("JungleBoulder_3_LODNear", new Vector3(0f, 1.5f, 9f), 75, 1.6f), ("JungleBoulder_1_LODNear", new Vector3(-0.5f, 1.5f, 5f), 10, 1.2f),
                ("JungleBoulder_2_LODNear", new Vector3(-5f, 3f, 24f), 110, 2.6f), ("JungleBoulder_3_LODNear", new Vector3(5.5f, 3f, 30f), 300, 2.4f),
                ("JungleBoulder_1_LODNear", new Vector3(0.5f, 3f, 25.5f), 20, 2.0f), ("JungleCliff_1_LODNear", new Vector3(-6.5f, 40f, 42f), 0, 1.0f),
                ("JungleCliff_3_LODNear", new Vector3(6.5f, 40f, 42f), 180, 1.0f), ("JungleBoulder_2_LODNear", new Vector3(-6.5f, 28f, 36f), 60, 1.2f) };
            foreach (var r in rocks)
            {
                var rp = AssetDatabase.LoadAssetAtPath<GameObject>(rd + r.prefab + ".prefab"); if (rp == null) continue;
                var ri = (GameObject)PrefabUtility.InstantiatePrefab(rp, dress.transform); ri.transform.localPosition = r.pos; ri.transform.localRotation = Quaternion.Euler(0, r.yaw, 0); ri.transform.localScale = Vector3.one * r.scale;
                foreach (var c in ri.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
            // voice zone
            var vz = Child(root.transform, "AnnoyedVoiceZone"); var bc = vz.AddComponent<BoxCollider>(); bc.isTrigger = true;
            bc.center = new Vector3(0, 22, 20.5f); bc.size = new Vector3(52, 52, 46);
            var zone = vz.AddComponent<AnnoyedVoiceZone>(); var so = new SerializedObject(zone); so.FindProperty("volume").objectReferenceValue = bc; so.ApplyModifiedPropertiesWithoutUndo();
            System.IO.Directory.CreateDirectory("Assets/_Game/Prefabs/Course");
            PrefabUtility.SaveAsPrefabAsset(root, path ?? PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return "ParkourAscent v2 saved: " + log;
        }

        static void Stair(GameObject gp, string n, float top, float z0, float z1, Material mat, TraversalMoves c)
        {
            Box(gp, n + "_C", new Vector3(-8, -3, z0), new Vector3(8, top, z1), mat, c);
            Box(gp, n + "_L", new Vector3(-25, -3, z0), new Vector3(-8, top, z1), mat, TraversalMoves.All);
            Box(gp, n + "_R", new Vector3(8, -3, z0), new Vector3(25, top, z1), mat, TraversalMoves.All);
        }

        const string MeshPath = "Assets/_Game/Art/Environment/ParkourAscent/PA_BoxMeshes.asset";
        static Mesh meshAsset;
        // unit cube with UVs in world metres (one texture tile per 4 m) so rock does not stretch on big boxes
        static Mesh UvBox(string name, Vector3 size, Mesh src)
        {
            var m = new Mesh { name = "PA_" + name };
            var v = src.vertices; var n = src.normals; var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 a = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                Vector3 p = new Vector3((v[i].x + 0.5f) * size.x, (v[i].y + 0.5f) * size.y, (v[i].z + 0.5f) * size.z);
                uv[i] = (a.x > 0.5f ? new Vector2(p.z, p.y) : a.y > 0.5f ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y)) / 4f;
            }
            m.vertices = v; m.normals = n; m.uv = uv; m.triangles = src.triangles; m.RecalculateBounds(); m.RecalculateTangents();
            if (meshAsset == null) { AssetDatabase.CreateAsset(m, MeshPath); meshAsset = m; } else AssetDatabase.AddObjectToAsset(m, MeshPath);
            return m;
        }

        static GameObject Child(Transform p, string n) { var g = new GameObject(n); g.transform.SetParent(p, false); return g; }

        static void Box(GameObject parent, string name, Vector3 min, Vector3 max, Material mat, TraversalMoves refuse)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = (min + max) * 0.5f; g.transform.localScale = max - min;
            if (mat != null) g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            g.GetComponent<MeshFilter>().sharedMesh = UvBox(name, max - min, g.GetComponent<MeshFilter>().sharedMesh);
            var ts = g.AddComponent<TraversalSurface>(); var so = new SerializedObject(ts); so.FindProperty("refuse").intValue = (int)refuse; so.ApplyModifiedPropertiesWithoutUndo();
            GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        static void Checkpoint(GameObject parent, string name, Vector3 pos)
        {
            var g = Child(parent.transform, name); g.transform.localPosition = pos; g.transform.localRotation = Quaternion.identity;
            var b = g.AddComponent<BoxCollider>(); b.isTrigger = true; b.size = new Vector3(8, 3, 2.4f); b.center = new Vector3(0, 1.5f, 0);
            g.AddComponent<Checkpoint>();
        }

        static void Hazard(GameObject parent, string name, Vector3 min, Vector3 max)
        {
            var g = Child(parent.transform, name); g.transform.localPosition = (min + max) * 0.5f;
            var b = g.AddComponent<BoxCollider>(); b.isTrigger = true; b.size = max - min;
            var h = g.AddComponent<WaterHazard>(); var so = new SerializedObject(h); so.FindProperty("kind").enumValueIndex = (int)WaterHazard.Kind.Gap; so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
