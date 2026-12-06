using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-059: "World/Course/Wire Hazards And Checkpoints". Finds the level designer's course markers in the open scene(s) by name and adds and configures the runtime components:
    ///   WaterHazard_Volume*  -> WaterHazard (kind Water; the collider is made a trigger, a box is added when there is none)
    ///   Hazard_GapFall*      -> WaterHazard (kind Gap)
    ///   Checkpoint_*         -> Checkpoint (a 4 x 3 x 4 m trigger box is added when there is no collider)
    /// Idempotent (a second run changes nothing), Undo-able, and marks the scenes dirty without saving: the scene owner reviews and saves.
    /// Not run automatically; JAM-059 hands it to the scene owner.
    /// </summary>
    public static class CourseHazardWiring
    {
        const string WaterPrefix = "WaterHazard_Volume";
        const string GapPrefix = "Hazard_GapFall";
        const string CheckpointPrefix = "Checkpoint_";

        [MenuItem("World/Course/Wire Hazards And Checkpoints")]
        public static void WireMenu() => Debug.Log(Wire());

        /// <summary>Runs the wiring over every loaded scene and returns a one-line report.</summary>
        public static string Wire()
        {
            int water = 0, gap = 0, checkpoints = 0, colliders = 0, already = 0;
            var scenesTouched = new HashSet<Scene>();
            var all = new List<Transform>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects()) all.AddRange(root.GetComponentsInChildren<Transform>(true));
            }
            foreach (Transform t in all)
            {
                string n = t.name;
                bool isWater = n.StartsWith(WaterPrefix, System.StringComparison.OrdinalIgnoreCase);
                bool isGap = n.StartsWith(GapPrefix, System.StringComparison.OrdinalIgnoreCase);
                bool isCheckpoint = n.StartsWith(CheckpointPrefix, System.StringComparison.OrdinalIgnoreCase);
                if (!isWater && !isGap && !isCheckpoint) continue;
                GameObject go = t.gameObject;
                bool changed = false;

                Collider col = go.GetComponent<Collider>();
                if (col == null)
                {
                    var box = Undo.AddComponent<BoxCollider>(go);
                    if (isCheckpoint) { box.size = new Vector3(4f, 3f, 4f); box.center = new Vector3(0f, 1.5f, 0f); }
                    col = box; colliders++; changed = true;
                }
                if (!col.isTrigger) { Undo.RecordObject(col, "Make trigger"); col.isTrigger = true; EditorUtility.SetDirty(col); changed = true; }

                if (isWater || isGap)
                {
                    WaterHazard hazard = go.GetComponent<WaterHazard>();
                    if (hazard == null) { hazard = Undo.AddComponent<WaterHazard>(go); changed = true; }
                    var so = new SerializedObject(hazard);
                    SerializedProperty kind = so.FindProperty("kind");
                    int want = isWater ? (int)WaterHazard.Kind.Water : (int)WaterHazard.Kind.Gap;
                    if (kind.enumValueIndex != want) { kind.enumValueIndex = want; changed = true; }
                    so.ApplyModifiedProperties();
                    if (isWater) water++; else gap++;
                }
                else
                {
                    if (go.GetComponent<Checkpoint>() == null) { Undo.AddComponent<Checkpoint>(go); changed = true; }
                    checkpoints++;
                }
                if (changed) { EditorUtility.SetDirty(go); scenesTouched.Add(go.scene); } else already++;
            }
            foreach (Scene s in scenesTouched) EditorSceneManager.MarkSceneDirty(s);
            return $"[CourseHazardWiring] water volumes={water} gap falls={gap} checkpoints={checkpoints} colliders added={colliders} already wired={already}; scenes marked dirty={scenesTouched.Count} (not saved: review, then save the scene)";
        }
    }
}
