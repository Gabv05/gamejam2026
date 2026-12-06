using UnityEditor;
using UnityEngine;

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
    }
}
