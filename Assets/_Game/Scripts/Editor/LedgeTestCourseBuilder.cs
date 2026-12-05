using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// Adds the ledge-climb and roll test geometry to the open scene as one "LedgeTestCourse" root (idempotent: replaces the same root).
    /// Existing greybox is untouched. Everything sits at z -22 (walls, front faces toward +z) and x 26 (drop ramp and platform), clear of the original greybox.
    ///   Walls (top height, x): 1.0 normal jump, no grab | 2.0, 2.6, 3.2 grab | 0.6 m deep narrow 2.6 | low ceiling over a 2.6 ledge, refuse | 3.8 too high, refuse | 0.2 m deep razor 2.6, refuse
    ///   Drop: 24 m ramp up to an 8 m platform at x 26, z -28 .. -36 (drops of 8 m from its edges; 6 m impact tests from a teleport).
    /// </summary>
    public static class LedgeTestCourseBuilder
    {
        const string RootName = "LedgeTestCourse";
        const string MatPath = "Assets/_Game/Prefabs/PlayerTestGreyAltMaterial.mat";

        [MenuItem("GameJam/Player/Add Ledge And Roll Test Course To Open Scene")]
        public static void AddMenu() => Debug.Log(AddToOpenScene(true));

        public static string AddToOpenScene(bool save)
        {
            var existing = GameObject.Find(RootName);
            if (existing != null) Object.DestroyImmediate(existing);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            var mat2 = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Prefabs/PlayerTestGreyMaterial.mat");
            var root = new GameObject(RootName).transform;
            const float z = -22f;       // wall centre line; front face at z + depth/2
            const float depth = 3f;

            Wall(root, mat, "Wall 1.0m (no grab)", -27f, 1.0f, 4f, depth, z);
            Wall(root, mat2, "Wall 2.0m", -21f, 2.0f, 4f, depth, z);
            Wall(root, mat, "Wall 2.6m", -15f, 2.6f, 4f, depth, z);
            Wall(root, mat2, "Wall 3.2m", -9f, 3.2f, 4f, depth, z);
            Wall(root, mat, "Narrow Ledge 2.6m (0.6 deep)", -3f, 2.6f, 4f, 0.6f, z + depth / 2f - 0.3f);
            // Low ceiling: 2.6 m ledge with a slab 1.5 m above its top (refuse: no headroom).
            Wall(root, mat2, "Wall 2.6m low ceiling", 3f, 2.6f, 4f, depth, z);
            Box(root, mat, "Low Ceiling slab (4.1 m)", new Vector3(3f, 2.6f + 1.5f + 0.15f, z), Quaternion.identity, new Vector3(4f, 0.3f, depth));
            Wall(root, mat, "Wall 3.8m (too high)", 9f, 3.8f, 4f, depth, z);
            Wall(root, mat2, "Razor Ledge 2.6m (0.2 deep)", 15f, 2.6f, 4f, 0.2f, z + depth / 2f - 0.1f);

            // Drop course: long ramp (about 23 degrees, under the 50 degree slope limit) up to an 8 m platform.
            const float platformTop = 8f;
            Vector3 bottom = new Vector3(26f, 0f, -10f);
            Vector3 topEnd = new Vector3(26f, platformTop, -28.5f);
            Vector3 dir = (topEnd - bottom);
            float len = dir.magnitude;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 centre = (bottom + topEnd) * 0.5f - rot * Vector3.up * 0.2f; // top surface through the end points (thickness 0.4)
            Box(root, mat2, "Drop Ramp to 8m", centre, rot, new Vector3(5f, 0.4f, len));
            Box(root, mat, "Drop Platform 8m", new Vector3(26f, platformTop - 0.2f, -33f), Quaternion.identity, new Vector3(8f, 0.4f, 9f));
            Box(root, mat2, "Drop Platform 8m support", new Vector3(26f, (platformTop - 0.4f) / 2f, -33f), Quaternion.identity, new Vector3(0.8f, platformTop - 0.4f, 0.8f));
            Box(root, mat, "Mid Platform 4m", new Vector3(36f, 3.8f, -20f), Quaternion.identity, new Vector3(5f, 0.4f, 5f));
            Box(root, mat2, "Mid Platform 4m support", new Vector3(36f, 1.8f, -20f), Quaternion.identity, new Vector3(0.8f, 3.6f, 0.8f));

            // Shimmy row (z -36, front faces toward +z at z -34.5): a wide 2.6 m wall with an outside corner on its left end (x -35)
            // and an inside corner on its right end (a return wall at x -23), then two short 2.6 m walls with a 3 m gap between them.
            const float sz = -36f;
            Wall(root, mat, "Shimmy Wide Wall 2.6m (x -35..-22)", -28.5f, 2.6f, 13f, depth, sz);
            Box(root, mat2, "Shimmy Return Wall 2.6m (inside corner at x -23)", new Vector3(-22.5f, 1.3f, sz + depth / 2f + 1f - 0.0f), Quaternion.identity, new Vector3(1f, 2.6f, 2f));
            Wall(root, mat2, "Shimmy Short Wall A 2.6m (x -15..-13)", -14f, 2.6f, 2f, depth, sz);
            Wall(root, mat2, "Shimmy Short Wall B 2.6m (x -10..-8)", -9f, 2.6f, 2f, depth, sz);

            // Free-standing pillar, 2.6 m tall, 2.5 m square, ledge on all four sides: walk round it by shimmying (four outside corners).
            Box(root, mat, "Shimmy Pillar 2.6m (2.5 square, x -30 z -28)", new Vector3(-30f, 1.3f, -28f), Quaternion.identity, new Vector3(2.5f, 2.6f, 2.5f));

            // Vault row: runs toward +z from z 20; obstacle fronts at z 29.75 (depth 0.5), x 12 .. 36, 4 m apart.
            const float vz = 30f;
            VaultBox(root, mat, "Vault 0.5m (x 12)", 12f, 0.5f, 0.5f, vz);
            VaultBox(root, mat2, "Vault 0.7m (x 16)", 16f, 0.7f, 0.5f, vz);
            VaultBox(root, mat, "Vault 0.9m (x 20)", 20f, 0.9f, 0.5f, vz);
            VaultBox(root, mat2, "Vault 1.1m (x 24)", 24f, 1.1f, 0.5f, vz);
            VaultBox(root, mat, "Vault deep 0.9m x 1.0 deep, refuse (x 28)", 28f, 0.9f, 1.0f, vz);
            VaultBox(root, mat2, "Vault tall 1.3m, refuse (x 32)", 32f, 1.3f, 0.5f, vz);
            VaultBox(root, mat, "Vault thin wall 0.9m x 0.1 (x 36)", 36f, 0.9f, 0.1f, vz);

            AddFootIkCourse(mat, mat2);

            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            if (save && !EditorSceneManager.SaveScene(root.gameObject.scene)) return "FAILED to save scene";
            return $"OK: {RootName} added with {root.childCount} pieces" + (save ? " and scene saved" : "");
        }

        const string IkRootName = "FootIKTestCourse";

        /// <summary>
        /// One row at z 8..16 (walk +z), x -38..-14, 5 m apart: 15 degree slope (x -36), 30 degree slope (x -31), steps with 0.15 m risers (x -26),
        /// uneven blocks 0.05..0.25 m (x -21) and a 0.5 m gap between two 0.1 m blocks (x -16). Existing geometry is untouched.
        /// </summary>
        static void AddFootIkCourse(Material mat, Material mat2)
        {
            var old = GameObject.Find(IkRootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(IkRootName).transform;
            const float z0 = 8f;
            Slope(root, mat, "IK Slope 15deg (x -36, z 8..14)", -36f, z0, 15f, 6f);
            Slope(root, mat2, "IK Slope 30deg (x -31, z 8..14)", -31f, z0, 30f, 6f);
            for (int i = 0; i < 10; i++)
                Box(root, mat, "IK Step " + (i + 1) + " (0.15 rise, 0.35 tread)", new Vector3(-26f, 0.15f * (i + 1) / 2f, z0 + 0.35f * i + 0.175f), Quaternion.identity, new Vector3(3f, 0.15f * (i + 1), 0.35f));
            float[] heights = { 0.05f, 0.15f, 0.10f, 0.25f, 0.08f, 0.20f };
            for (int i = 0; i < heights.Length; i++)
                Box(root, i % 2 == 0 ? mat : mat2, "IK Uneven Block " + heights[i].ToString("F2") + "m", new Vector3(-21f, heights[i] / 2f, z0 + 0.6f * i + 0.3f), Quaternion.identity, new Vector3(3f, heights[i], 0.6f));
            Box(root, mat, "IK Gap Block A 0.10m", new Vector3(-16f, 0.05f, z0 + 0.75f), Quaternion.identity, new Vector3(3f, 0.1f, 1.5f));
            Box(root, mat, "IK Gap Block B 0.10m (gap 0.5)", new Vector3(-16f, 0.05f, z0 + 2.75f), Quaternion.identity, new Vector3(3f, 0.1f, 1.5f));
        }

        static void Slope(Transform parent, Material m, string name, float x, float z0, float degrees, float length)
        {
            Quaternion rot = Quaternion.Euler(-degrees, 0f, 0f);
            Vector3 dir = rot * Vector3.forward, up = rot * Vector3.up;
            Vector3 centre = new Vector3(x, 0f, z0) + dir * (length / 2f) - up * 0.2f; // top surface starts at ground level at z0
            Box(parent, m, name, centre, rot, new Vector3(3f, 0.4f, length));
        }

        static void VaultBox(Transform parent, Material m, string name, float x, float height, float depth, float z) =>
            Box(parent, m, name, new Vector3(x, height / 2f, z), Quaternion.identity, new Vector3(3f, height, depth));

        static void Wall(Transform parent, Material m, string name, float x, float height, float width, float depth, float centreZ) =>
            Box(parent, m, name, new Vector3(x, height / 2f, centreZ), Quaternion.identity, new Vector3(width, height, depth));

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
    }
}
