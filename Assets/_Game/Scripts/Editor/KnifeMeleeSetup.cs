using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-033 setup: builds the placeholder knife prefab (primitives, no colliders) and the KnifeConfig asset, and adds PlayerMelee + KnifeHolder to Player.prefab.
    /// Every step is idempotent (a second run changes nothing). The animator layers come from AdventurerControllerBuilder, the clips from CanopyScoutClipImporter.
    /// To use the real knife later, assign your prefab to KnifeHolder.knifePrefab on Player.prefab; this class is not needed again.
    /// </summary>
    public static class KnifeMeleeSetup
    {
        public const string Folder = "Assets/_Game/Prefabs/Knife";
        public const string KnifePrefabPath = Folder + "/KnifePlaceholder.prefab";
        public const string ConfigPath = Folder + "/KnifeConfig.asset";
        public const string MaterialPath = "Assets/_Game/Art/Materials/KnifePlaceholder.mat";
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";
        const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";

        // Placeholder dimensions (metres): handle 0.11, blade 0.22. The prefab origin is the middle of the handle (the grip), +Y is the blade.
        const float HandleLength = 0.11f, BladeLength = 0.22f;

        [MenuItem("GameJam/Player/Knife/1 Build Placeholder Knife Prefab + Config")]
        public static void BuildAssetsMenu() => Debug.Log(BuildAssets());

        [MenuItem("GameJam/Player/Knife/2 Add PlayerMelee + KnifeHolder To Player Prefab")]
        public static void AddToPlayerMenu() => Debug.Log(AddToPlayerPrefab());

        public static string BuildAssets()
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            EnsureFolder("Assets/_Game/Prefabs", "Knife");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader) { name = "KnifePlaceholder" };
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.62f, 0.64f, 0.67f));
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.62f, 0.64f, 0.67f));
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.7f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.55f);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            string result;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(KnifePrefabPath) == null)
            {
                var root = new GameObject("KnifePlaceholder");
                try
                {
                    Primitive(root.transform, "Handle", new Vector3(0f, -0.0093f, 0f), new Vector3(0.024f, HandleLength, 0.024f), mat);
                    Primitive(root.transform, "Blade", new Vector3(0f, 0.0457f + BladeLength * 0.5f, 0f), new Vector3(0.028f, BladeLength, 0.006f), mat);
                    var tip = new GameObject("Tip").transform;
                    tip.SetParent(root.transform, false);
                    tip.localPosition = new Vector3(0f, 0.0457f + BladeLength, 0f); // modeller socket: pommel -0.0643, guard 0.0457, tip 0.2657
                    PrefabUtility.SaveAsPrefabAsset(root, KnifePrefabPath);
                }
                finally { Object.DestroyImmediate(root); }
                result = "created " + KnifePrefabPath;
            }
            else result = "kept " + KnifePrefabPath;

            if (AssetDatabase.LoadAssetAtPath<KnifeConfig>(ConfigPath) == null)
            {
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<KnifeConfig>(), ConfigPath);
                result += "; created " + ConfigPath;
            }
            else result += "; kept " + ConfigPath;
            AssetDatabase.SaveAssets();
            return "Knife assets: " + result;
        }

        public static string AddToPlayerPrefab()
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            var knifePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KnifePrefabPath);
            var config = AssetDatabase.LoadAssetAtPath<KnifeConfig>(ConfigPath);
            if (knifePrefab == null || config == null) return "ABORT: run '1 Build Placeholder Knife Prefab + Config' first.";
            var attack = AssetDatabase.LoadAllAssetsAtPath(InputAssetPath).OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && r.action.actionMap != null && r.action.actionMap.name == "Player" && r.action.name == "Attack");
            if (attack == null) return "ABORT: no Player/Attack InputActionReference in " + InputAssetPath;

            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var controller = root.GetComponent<PlayerController>();
                if (controller == null) return "ABORT: PlayerController is not on the Player.prefab root";

                var melee = root.GetComponent<PlayerMelee>();
                if (melee == null) melee = root.AddComponent<PlayerMelee>();
                var mso = new SerializedObject(melee);
                mso.FindProperty("config").objectReferenceValue = config;
                mso.FindProperty("attackAction").objectReferenceValue = attack;
                mso.FindProperty("controller").objectReferenceValue = controller;
                mso.ApplyModifiedPropertiesWithoutUndo();

                var holder = root.GetComponent<KnifeHolder>();
                if (holder == null) holder = root.AddComponent<KnifeHolder>();
                var hso = new SerializedObject(holder);
                var prefabProp = hso.FindProperty("knifePrefab");
                if (prefabProp.objectReferenceValue == null) prefabProp.objectReferenceValue = knifePrefab; // never overwrite the real knife
                hso.FindProperty("controller").objectReferenceValue = controller;
                hso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return $"Player.prefab: PlayerMelee (config {ConfigPath}, action {attack.name}) and KnifeHolder (prefab {AssetDatabase.GetAssetPath(prefabProp.objectReferenceValue)}) set";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void Primitive(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // no colliders on the placeholder
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
        }
    }
}
