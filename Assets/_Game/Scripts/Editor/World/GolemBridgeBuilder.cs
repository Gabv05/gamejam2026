using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-082: builds Prefabs/World/GolemBridge/* (rock, socket, summon point, set), Prefabs/World/EndingTrigger.prefab and the AC_RockGolem_Bridge controller.
    /// Menu World/Golem Bridge/Rebuild Prefabs. Overwrites those assets (scene instances keep working); never touches a scene or Gab's golem assets.
    /// </summary>
    public static class GolemBridgeBuilder
    {
        const string Dir = "Assets/_Game/Prefabs/World/GolemBridge";
        const string SrcController = "Assets/_Game/Art/Animations/RockGolem/AC_RockGolem.controller";
        const string BridgeController = "Assets/_Game/Art/Animations/RockGolem/AC_RockGolem_Bridge.controller";

        [MenuItem("World/Golem Bridge/Rebuild Prefabs")]
        public static void RebuildMenu() => Debug.Log("Golem bridge prefabs: " + Build());

        public static string Build()
        {
            Directory.CreateDirectory(Dir + "/Materials");
            AssetDatabase.Refresh();

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(BridgeController) == null) AssetDatabase.CopyAsset(SrcController, BridgeController);
            var ctl = AssetDatabase.LoadAssetAtPath<AnimatorController>(BridgeController);
            var sm = ctl.layers[0].stateMachine;
            foreach (var s in sm.states) if (s.state.name == "Dormant") sm.defaultState = s.state;
            EditorUtility.SetDirty(ctl);

            Material glow = Mat("M_GolemRuneGlow", new Color(0.25f, 0.12f, 0.02f), new Color(2.2f, 1.1f, 0.2f), false);
            Material stone = Mat("M_GolemRuneStone", new Color(0.18f, 0.15f, 0.12f), null, false);
            Material ghost = Mat("M_BridgeGhost", new Color(0.3f, 0.9f, 1f), null, true);
            var rockMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BK/PureNature_Jungle/Models/Rocks/Textures/Materials/Block_1.mat");

            { // rock
                var root = new GameObject("BridgeRock");
                var v = Prim(PrimitiveType.Cube, "Mesh", root.transform, Vector3.zero, new Vector3(10, 5, 20), rockMat);
                v.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                root.AddComponent<BoxCollider>().size = new Vector3(10, 5, 20);
                Save(root, Dir + "/BridgeRock.prefab");
            }
            { // socket ghost outline: one line through all 12 box edges
                var root = new GameObject("BridgeSocket");
                var g = new GameObject("Ghost"); g.transform.SetParent(root.transform, false);
                var lr = g.AddComponent<LineRenderer>();
                lr.useWorldSpace = false; lr.widthMultiplier = 0.2f; lr.sharedMaterial = ghost; lr.numCornerVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                Vector3 h = new Vector3(5, 2.5f, 10);
                Vector3 C(int i, bool top) => new Vector3((i == 1 || i == 2) ? h.x : -h.x, top ? h.y : -h.y, (i >= 2) ? h.z : -h.z);
                var pts = new List<Vector3> { C(0, false), C(1, false), C(2, false), C(3, false), C(0, false), C(0, true), C(1, true), C(1, false), C(1, true), C(2, true), C(2, false), C(2, true), C(3, true), C(3, false), C(3, true), C(0, true) };
                lr.positionCount = pts.Count; lr.SetPositions(pts.ToArray());
                Save(root, Dir + "/BridgeSocket.prefab");
            }
            { // summon point
                var root = new GameObject("GolemSummonPoint"); root.AddComponent<GolemSummonPoint>();
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Runes/PF_GolemSummonCircle_Model.prefab"));
                model.transform.SetParent(root.transform, false); // modeller's rune circle (dais and standing stones carry their own colliders)
                Save(root, Dir + "/GolemSummonPoint.prefab");
            }
            { // ending trigger
                var root = new GameObject("EndingTrigger"); root.AddComponent<GameEnding>();
                var bc = root.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(8, 8, 8); bc.center = new Vector3(0, 4, 0);
                Save(root, "Assets/_Game/Prefabs/World/EndingTrigger.prefab");
            }
            BuildSet();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return Dir;
        }

        static void BuildSet()
        {
            var sc = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject Inst(string p, Transform par, string n, Vector3 pos, Vector3 euler)
                {
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(p), sc);
                    g.name = n; g.transform.SetParent(par, false); g.transform.localPosition = pos; g.transform.localEulerAngles = euler; return g;
                }
                Transform Empty(string n, Transform par, Vector3 pos, Vector3 euler)
                {
                    var g = new GameObject(n); g.transform.SetParent(par, false); g.transform.localPosition = pos; g.transform.localEulerAngles = euler; return g.transform;
                }
                var root = new GameObject("GolemBridgeSet");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, sc);
                var seq = root.AddComponent<GolemBridgeSequence>();
                // +X is the bridge direction; origin is the golem's resting spot. Rock 18.5 m ahead, socket 28.8 m ahead.
                var golem = Empty("Golem", root.transform, Vector3.zero, new Vector3(0, 90, 0));
                var model = Inst("Assets/_Game/Prefabs/Characters/PF_RockGolem.prefab", golem, "Model", Vector3.zero, new Vector3(0, 180, 0)); // FBX faces -Z
                model.GetComponent<CapsuleCollider>().enabled = false;
                var anim = model.GetComponentInChildren<Animator>();
                anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BridgeController);
                var carry = Empty("CarryPoint", golem, new Vector3(0, 9f, 5.8f), new Vector3(0, -90, 0));
                var rock = Inst(Dir + "/BridgeRock.prefab", root.transform, "BridgeRock", new Vector3(18.5f, 2.5f, 3.8f), Vector3.zero);
                var socket = Inst(Dir + "/BridgeSocket.prefab", root.transform, "BridgeSocket", new Vector3(28.8f, 2.5f, 3.8f), Vector3.zero);
                var summon = Inst(Dir + "/GolemSummonPoint.prefab", root.transform, "GolemSummonPoint", new Vector3(0, 0, -10f), Vector3.zero);
                var wp = Empty("Waypoints", root.transform, Vector3.zero, Vector3.zero);
                var stand = Empty("RockApproach", wp, new Vector3(12.7f, 0, 3.8f), new Vector3(0, 90, 0));
                var w1 = Empty("Carry_1", wp, new Vector3(17.8f, 0, 3.8f), Vector3.zero);
                var w2 = Empty("Carry_2_SetDownStand", wp, new Vector3(23f, 0, 3.8f), new Vector3(0, 90, 0));
                var ret = Empty("ReturnSpot", wp, new Vector3(23f, 0, -12f), new Vector3(0, 90, 0));
                var so = new SerializedObject(seq);
                void R(string n, Object o) { so.FindProperty(n).objectReferenceValue = o; }
                R("golem", golem); R("animator", anim); R("rock", rock.transform); R("rockCollider", rock.GetComponent<BoxCollider>());
                R("carryPoint", carry); R("socket", socket.transform); R("socketGhost", socket.transform.Find("Ghost").gameObject);
                R("rockApproach", stand); R("returnSpot", ret);
                var l = so.FindProperty("carryWaypoints"); l.arraySize = 2;
                l.GetArrayElementAtIndex(0).objectReferenceValue = w1; l.GetArrayElementAtIndex(1).objectReferenceValue = w2;
                so.ApplyModifiedPropertiesWithoutUndo();
                var so2 = new SerializedObject(summon.GetComponent<GolemSummonPoint>());
                so2.FindProperty("sequence").objectReferenceValue = seq; so2.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Dir + "/GolemBridgeSet.prefab");
            }
            finally { EditorSceneManager.ClosePreviewScene(sc); }
        }

        static Material Mat(string name, Color c, Color? emission, bool unlit)
        {
            string p = Dir + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            if (!unlit) m.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject Prim(PrimitiveType t, string n, Transform par, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(t); g.name = n;
            g.transform.SetParent(par, false); g.transform.localPosition = pos; g.transform.localScale = scale;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        static void Save(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }
    }
}
