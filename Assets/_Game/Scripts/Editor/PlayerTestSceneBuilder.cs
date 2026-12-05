using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GameJam.Editor
{
    /// <summary>
    /// Builds the Player prefab, its config assets and the CharacterTest greybox scene.
    /// "Create missing" never overwrites existing assets, so a skinned prefab is safe.
    /// </summary>
    public static class PlayerTestSceneBuilder
    {
        const string PrefabDir = "Assets/_Game/Prefabs";
        const string MovementConfigPath = PrefabDir + "/PlayerMovementConfig.asset";
        const string CameraConfigPath = PrefabDir + "/PlayerCameraConfig.asset";
        const string DebugMaterialPath = PrefabDir + "/PlayerDebugMaterial.mat";
        const string IndicatorMaterialPath = PrefabDir + "/PlayerDebugIndicatorMaterial.mat";
        const string PrefabPath = PrefabDir + "/Player.prefab";
        const string ScenePath = "Assets/_Game/Scenes/CharacterTest.unity";
        const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";

        [MenuItem("GameJam/Player/Create Missing Test Assets (prefab, configs)")]
        public static void CreateMissingAssets()
        {
            GetOrCreateAsset<PlayerMovementConfig>(MovementConfigPath);
            GetOrCreateAsset<PlayerCameraConfig>(CameraConfigPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) BuildPrefab();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("GameJam/Player/Rebuild Player Prefab (OVERWRITES Player.prefab)")]
        public static void RebuildPrefabMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild Player prefab",
                    "This replaces Assets/_Game/Prefabs/Player.prefab, discarding any skin you added. Continue?", "Rebuild", "Cancel"))
                return;
            GetOrCreateAsset<PlayerMovementConfig>(MovementConfigPath);
            GetOrCreateAsset<PlayerCameraConfig>(CameraConfigPath);
            BuildPrefab();
        }

        [MenuItem("GameJam/Player/Rebuild CharacterTest Scene (OVERWRITES CharacterTest.unity)")]
        public static void RebuildSceneMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild CharacterTest scene",
                    "This opens a new scene and overwrites Assets/_Game/Scenes/CharacterTest.unity. Continue?", "Rebuild", "Cancel"))
                return;
            BuildScene();
        }

        /// <summary>Headless-friendly entry: assets, prefab if missing, then the scene. Returns a status line.</summary>
        public static string BuildAll()
        {
            CreateMissingAssets();
            return BuildScene();
        }

        // ---- Prefab ---------------------------------------------------------------------------

        static void BuildPrefab()
        {
            var root = new GameObject("Player") { tag = "Player" };
            try
            {
                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.radius = 0.4f;
                cc.center = new Vector3(0f, 0.9f, 0f);
                cc.skinWidth = 0.05f;
                cc.minMoveDistance = 0f;
                cc.slopeLimit = 50f;
                cc.stepOffset = 0.4f;

                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);

                var camTarget = new GameObject("CameraTarget").transform;
                camTarget.SetParent(root.transform, false);
                camTarget.localPosition = new Vector3(0f, 1.6f, 0f);

                SkinVisual(visual);

                var controller = root.AddComponent<PlayerController>();
                var so = new SerializedObject(controller);
                so.FindProperty("config").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PlayerMovementConfig>(MovementConfigPath);
                so.FindProperty("moveAction").objectReferenceValue = FindAction("Move");
                so.FindProperty("jumpAction").objectReferenceValue = FindAction("Jump");
                so.FindProperty("sprintAction").objectReferenceValue = FindAction("Sprint");
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("cameraTarget").objectReferenceValue = camTarget;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        const string ModelPath = "Assets/_Game/Art/Models/CanopyScoutV2/CanopyScoutV2.fbx"; // Canopy Scout V2 replaces the Adventurer skin
        const string ModelMaterialPath = "Assets/_Game/Art/Materials/CanopyScoutV2.mat";
        const string AnimatorControllerPath = "Assets/_Game/Art/Animations/Adventurer.controller";

        // JAM-007: the Adventurer replaces the debug capsule. Animator on the model root, root motion off.
        static void SkinVisual(Transform visual)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (fbx == null) { Debug.LogWarning($"{ModelPath} missing; Visual left empty."); return; }
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visual);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.transform.localScale = Vector3.one;
            var anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ModelPath);
            var skin = AssetDatabase.LoadAssetAtPath<Material>(ModelMaterialPath);
            if (skin != null)
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = skin; r.sharedMaterials = mats;
                }
            anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AnimatorControllerPath);
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            var driver = model.AddComponent<PlayerAnimatorDriver>();
            var so = new SerializedObject(driver);
            so.FindProperty("animator").objectReferenceValue = anim;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildDebugCapsule(Transform parent)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "DebugCapsule_DELETE_ME";
            body.tag = "EditorOnly"; // stripped from builds; delete once the real skin is in
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f); // 1.8 m tall, 0.4 m radius
            body.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateMaterial(DebugMaterialPath, new Color(0.25f, 0.55f, 0.95f));

            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "FacingIndicator";
            nose.tag = "EditorOnly";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(body.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.3f, 0.6f);
            nose.transform.localScale = new Vector3(0.3f, 0.2f, 0.5f);
            nose.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateMaterial(IndicatorMaterialPath, new Color(1f, 0.55f, 0.1f));
        }

        static InputActionReference FindAction(string actionName)
        {
            return AssetDatabase.LoadAllAssetsAtPath(InputAssetPath)
                .OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && r.action.actionMap != null
                                     && r.action.actionMap.name == "Player" && r.action.name == actionName);
        }

        // ---- Scene ----------------------------------------------------------------------------

        public static string BuildScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene open = SceneManager.GetSceneAt(i);
                if (open.isDirty) return $"ABORT: scene '{open.name}' has unsaved changes. Save or discard, then rerun.";
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return "ABORT: Player.prefab missing. Run Create Missing Test Assets first.";

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Light
            var light = Object.FindAnyObjectByType<Light>();
            if (light != null)
            {
                light.name = "Directional Light";
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                light.shadows = LightShadows.Soft;
            }

            BuildGreybox();
            LedgeTestCourseBuilder.AddToOpenScene(false);

            // Player
            var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            player.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 0f), Quaternion.identity);
            var controller = player.GetComponent<PlayerController>();

            // Camera + Brain
            Camera cam = Camera.main;
            cam.name = "Main Camera";
            var brain = cam.GetComponent<CinemachineBrain>();
            if (brain == null) brain = cam.gameObject.AddComponent<CinemachineBrain>();
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;       // character moves in Update
            brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;

            var rigGo = new GameObject("CM Player Camera");
            var vcam = rigGo.AddComponent<CinemachineCamera>();
            vcam.Follow = controller.CameraTarget;
            vcam.LookAt = controller.CameraTarget;
            vcam.Lens.FieldOfView = 60f;
            vcam.Lens.NearClipPlane = 0.1f;

            var orbital = rigGo.AddComponent<CinemachineOrbitalFollow>();
            orbital.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbital.Radius = 4.5f;
            var tracker = orbital.TrackerSettings;
            tracker.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace; // independent of the character's facing
            tracker.PositionDamping = new Vector3(0.12f, 0.25f, 0.12f);
            orbital.TrackerSettings = tracker;

            var composer = rigGo.AddComponent<CinemachineRotationComposer>();
            composer.Damping = new Vector2(0.15f, 0.25f);

            var deoccluder = rigGo.AddComponent<CinemachineDeoccluder>();
            deoccluder.CollideAgainst = ~0;
            deoccluder.IgnoreTag = "Player";
            deoccluder.MinimumDistanceFromTarget = 0.2f; // clearance between head and a wall behind the player is only ~0.45 m
            var avoid = deoccluder.AvoidObstacles;
            avoid.Enabled = true;
            avoid.CameraRadius = 0.25f;
            avoid.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
            avoid.Damping = 0.2f;
            avoid.DampingWhenOccluded = 0.05f;
            deoccluder.AvoidObstacles = avoid;

            var rig = rigGo.AddComponent<PlayerCameraRig>();
            var rso = new SerializedObject(rig);
            rso.FindProperty("config").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PlayerCameraConfig>(CameraConfigPath);
            rso.FindProperty("orbital").objectReferenceValue = orbital;
            rso.FindProperty("lookAction").objectReferenceValue = FindAction("Look");
            rso.FindProperty("player").objectReferenceValue = controller;
            rso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            return saved ? $"OK: saved {ScenePath}" : "FAILED to save scene";
        }

        static void BuildGreybox()
        {
            var parent = new GameObject("Greybox").transform;
            var mat = GetOrCreateMaterial(PrefabDir + "/PlayerTestGreyMaterial.mat", new Color(0.62f, 0.62f, 0.64f));
            var matAlt = GetOrCreateMaterial(PrefabDir + "/PlayerTestGreyAltMaterial.mat", new Color(0.42f, 0.45f, 0.5f));

            Box(parent, mat, "Ground 80x80", new Vector3(0, -0.5f, 0), new Vector3(80, 1, 80));

            // Stairs: 6 steps, 0.2 m rise each (auto-step limit 0.4), then a platform.
            for (int i = 0; i < 6; i++)
            {
                float h = 0.2f * (i + 1);
                Box(parent, matAlt, $"Stair {i + 1}", new Vector3(-6, h / 2f, 4 + 0.6f * i), new Vector3(3, h, 0.6f));
            }
            Box(parent, mat, "Stair Platform 1.2m", new Vector3(-6, 0.6f, 4 + 0.6f * 6 + 1.5f), new Vector3(3, 1.2f, 3));

            // Jump ledges: 0.8 m, 1.3 m (clearable with jump 1.5 m), 2.5 m (not clearable).
            Box(parent, matAlt, "Ledge 0.8m", new Vector3(0, 0.4f, 8), new Vector3(3, 0.8f, 2));
            Box(parent, matAlt, "Ledge 1.3m", new Vector3(4, 0.65f, 8), new Vector3(3, 1.3f, 2));
            Box(parent, matAlt, "Wall 2.5m", new Vector3(8, 1.25f, 8), new Vector3(3, 2.5f, 2));

            // Coyote gap: two 1.0 m platforms with a 2 m gap (jump onto the first from the 0.8 m ledge or a run-up).
            Box(parent, mat, "Gap Platform A", new Vector3(0, 0.5f, 16), new Vector3(4, 1, 4));
            Box(parent, mat, "Gap Platform B", new Vector3(0, 0.5f, 22), new Vector3(4, 1, 4));
            Box(parent, matAlt, "Gap Approach Ramp (20 deg)", new Vector3(0, 0.34f, 12.3f), Quaternion.Euler(-20f, 0, 0), new Vector3(4, 0.2f, 3.2f));

            // Ramps: walkable 20 deg and steep 55 deg (should slide).
            Box(parent, matAlt, "Ramp 20 deg", new Vector3(-12, 1.3f, 12), Quaternion.Euler(-20f, 0, 0), new Vector3(4, 0.3f, 8));
            Box(parent, matAlt, "Ramp 55 deg (steep)", new Vector3(-18, 1.65f, 12), Quaternion.Euler(-55f, 0, 0), new Vector3(4, 0.3f, 4));

            // Camera tests: wall right behind the spawn, a pillar cluster, a low roof on pillars.
            Box(parent, matAlt, "Camera Wall behind spawn", new Vector3(0, 2, -6), new Vector3(8, 4, 0.5f));
            for (int i = 0; i < 4; i++)
                Box(parent, mat, $"Pillar {i + 1}", new Vector3(10 + (i % 2) * 2.5f, 1.5f, -3 - (i / 2) * 2.5f), new Vector3(0.6f, 3, 0.6f));
            Box(parent, matAlt, "Roof 2.6m", new Vector3(16, 2.6f, 4), new Vector3(7, 0.3f, 7));
            foreach (var p in new[] { new Vector2(13f, 1f), new Vector2(19f, 1f), new Vector2(13f, 7f), new Vector2(19f, 7f) })
                Box(parent, mat, "Roof Pillar", new Vector3(p.x, 1.25f, p.y), new Vector3(0.5f, 2.5f, 0.5f));

            // Scale reference: 1 m cube next to spawn.
            Box(parent, matAlt, "1m Reference Cube", new Vector3(3, 0.5f, 2), Vector3.one);
        }

        static void Box(Transform parent, Material m, string name, Vector3 pos, Vector3 scale) =>
            Box(parent, m, name, pos, Quaternion.identity, scale);

        static void Box(Transform parent, Material m, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        // ---- Helpers --------------------------------------------------------------------------

        static T GetOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static Material GetOrCreateMaterial(string path, Color colour)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
