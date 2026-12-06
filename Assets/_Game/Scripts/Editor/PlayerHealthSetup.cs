using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-051 setup: adds PlayerHealth to Player.prefab. Re-runnable (a second run changes nothing). The animator states come from AdventurerControllerBuilder,
    /// the clip import settings from CanopyScoutClipImporter.
    /// </summary>
    public static class PlayerHealthSetup
    {
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";

        [MenuItem("GameJam/Player/Add PlayerHealth To Player Prefab")]
        public static void AddToPlayerMenu() => Debug.Log(AddToPlayerPrefab());

        public static string AddToPlayerPrefab()
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (root.GetComponent<PlayerController>() == null) return "ABORT: no PlayerController on " + PlayerPrefabPath;
                if (root.GetComponent<PlayerHealth>() != null) return "PlayerHealth already on " + PlayerPrefabPath + " (unchanged)";
                root.AddComponent<PlayerHealth>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return "PlayerHealth added to " + PlayerPrefabPath;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [MenuItem("GameJam/Player/Wire Combat Stance Aim Action To Player Prefab")]
        public static void WireAimMenu() => Debug.Log(WireAimAction());

        /// <summary>JAM-051 part 2: assigns the Player/Aim InputActionReference (right mouse button, gamepad left trigger) to PlayerController.aimAction. Re-runnable.</summary>
        public static string WireAimAction()
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            var aim = AssetDatabase.LoadAllAssetsAtPath("Assets/InputSystem_Actions.inputactions").OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && r.action.actionMap != null && r.action.actionMap.name == "Player" && r.action.name == "Aim");
            if (aim == null) return "ABORT: no Player/Aim InputActionReference in Assets/InputSystem_Actions.inputactions (reimport the asset).";
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var controller = root.GetComponent<PlayerController>();
                if (controller == null) return "ABORT: no PlayerController on " + PlayerPrefabPath;
                var so = new SerializedObject(controller);
                var prop = so.FindProperty("aimAction");
                if (prop.objectReferenceValue == aim) return "aimAction already wired (unchanged)";
                prop.objectReferenceValue = aim;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return "aimAction wired to Player/Aim on " + PlayerPrefabPath;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
