using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-021 asset generation: RopeSwingConfig asset, hemp rope material and texture, Rope prefab, the rope module on Player.prefab, and the
    /// temporary RopeDev greybox scene (copied from CharacterTest, which is never edited). Every step is idempotent.
    /// </summary>
    public static class RopeAssetBuilder
    {
        public const string Dir = "Assets/_Game/Prefabs/Rope";
        public const string ConfigPath = Dir + "/RopeSwingConfig.asset";
        public const string MaterialPath = Dir + "/RopeHemp.mat";
        public const string TexturePath = Dir + "/RopeHempTwist.png";
        public const string RopePrefabPath = Dir + "/Rope.prefab";
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";
        const string SourceScene = "Assets/_Game/Scenes/CharacterTest.unity";
        public const string DevScenePath = "Assets/_Game/Scenes/RopeDev.unity";

        [MenuItem("GameJam/Rope/Build Rope Assets (config, material, prefab, Player module)")]
        public static void BuildAssetsMenu() => Debug.Log(BuildAssets());

        [MenuItem("GameJam/Rope/Rebuild RopeDev Scene (OVERWRITES RopeDev.unity)")]
        public static void BuildSceneMenu() => Debug.Log(BuildDevScene());

        public static string BuildAssets()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
            var cfg = EnsureConfig();
            var mat = EnsureBraidMaterial();
            var prefab = BuildRopePrefab(cfg, mat);
            string player = AddModuleToPlayerPrefab(cfg);
            AssetDatabase.SaveAssets();
            return $"config={cfg != null} material={mat != null} ropePrefab={prefab != null} player: {player}";
        }

        static RopeSwingConfig EnsureConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<RopeSwingConfig>(ConfigPath);
            if (cfg != null) return cfg;
            cfg = ScriptableObject.CreateInstance<RopeSwingConfig>();
            AssetDatabase.CreateAsset(cfg, ConfigPath);
            return cfg;
        }

        // ---- JAM-034 braided rope maps (Lewis, canopy-scout-unity-rope 2) ----
        public const string TexDir = "Assets/_Game/Art/Textures/Rope";
        public const string BraidMaterialPath = Dir + "/RopeBraid.mat";
        const string TexSourceDir = "/Users/lewis/Desktop/AiYesGames/cut-grass-agents/output/canopy-scout-unity-rope 2";
        static readonly string[] TexNames = { "Rope_BaseColor", "Rope_Normal", "Rope_MetallicSmoothness" };

        static Texture2D ImportRopeTexture(string name)
        {
            string dest = $"{TexDir}/{name}.png";
            if (!Directory.Exists(TexDir)) Directory.CreateDirectory(TexDir);
            string src = $"{TexSourceDir}/{name}.png";
            if (!File.Exists(dest) && File.Exists(src)) File.Copy(src, dest);
            if (!File.Exists(dest)) return null;
            AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(dest);
            imp.textureType = name == "Rope_Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = name == "Rope_BaseColor";
            imp.alphaSource = name == "Rope_MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = false;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 1024;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dest);
        }

        static Material EnsureBraidMaterial()
        {
            var baseMap = ImportRopeTexture(TexNames[0]);
            var normal = ImportRopeTexture(TexNames[1]);
            var metal = ImportRopeTexture(TexNames[2]);
            if (baseMap == null || normal == null || metal == null) { Debug.LogWarning("RopeAssetBuilder: rope maps missing, falling back to RopeHemp."); return EnsureMaterial(); }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BraidMaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "RopeBraid" };
                AssetDatabase.CreateAsset(mat, BraidMaterialPath);
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetTextureScale("_BaseMap", Vector2.one);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.2f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", metal);
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);   // Metallic Alpha
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureMaterial()
        {
            var tex = EnsureTexture();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "RopeHemp" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Smoothness", 0.05f);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // Three-strand hemp twist: diagonal bands that tile along the rope (Rope.png contact sheet: golden brown strands with a lighter ridge).
        static Texture2D EnsureTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (existing != null) return existing;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var dark = new Color(0.45f, 0.31f, 0.15f);
            var mid = new Color(0.69f, 0.51f, 0.27f);
            var light = new Color(0.82f, 0.66f, 0.38f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float band = Mathf.Repeat(u * 3f + v * 1.0f, 1f);      // three strands, twisting along the length
                    float ridge = Mathf.Sin(band * Mathf.PI);
                    var c = Color.Lerp(dark, Color.Lerp(mid, light, ridge), Mathf.Clamp01(ridge * 1.3f));
                    float fuzz = (Mathf.PerlinNoise(x * 0.9f, y * 0.9f) - 0.5f) * 0.12f;
                    tex.SetPixel(x, y, new Color(c.r + fuzz, c.g + fuzz, c.b + fuzz, 1f));
                }
            tex.Apply();
            File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        public const string MeshPath = Dir + "/RopeTube.asset";
        // JAM-037: 96 bones (one ring each, about 5 cm apart on a 5 m rope) and 24 sides, so bends read as a curve and the tube as round.
        public const int BoneCount = 96;
        public const float RopeRadius = 0.02f;   // 4 cm rope (was 9 cm: Lewis, "too thick")
        public const int RadialSegments = 16;
        // V repeat length. 2 x circumference keeps the 512x1024 braid undistorted (about 6.3 x diameter); README minimum was 4 x diameter.
        const float MetersPerRepeat = 2f * Mathf.PI * RopeRadius;

        // JAM-034: idempotent. Creates the prefab if missing, otherwise upgrades it in place (keeps the GUID and scene overrides):
        // removes the stiff LineRenderer, adds the skinned tube with its bone chain, RopeBendVisual and the link on RopeAnchor.
        static GameObject BuildRopePrefab(RopeSwingConfig cfg, Material mat)
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(RopePrefabPath) != null;
            GameObject root = exists ? PrefabUtility.LoadPrefabContents(RopePrefabPath) : new GameObject("Rope");
            try
            {
                if (!exists)
                {
                    var mount = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    mount.name = "Mount";
                    Object.DestroyImmediate(mount.GetComponent<Collider>());
                    mount.transform.SetParent(root.transform, false);
                    mount.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                    mount.transform.localScale = new Vector3(0.28f, 0.08f, 0.28f);
                    var mountMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Prefabs/PlayerTestGreyAltMaterial.mat");
                    if (mountMat != null) mount.GetComponent<MeshRenderer>().sharedMaterial = mountMat;
                }
                var anchor = root.GetComponent<RopeAnchor>();
                if (anchor == null) anchor = root.AddComponent<RopeAnchor>();

                var oldLine = root.transform.Find("Line");
                if (oldLine != null) Object.DestroyImmediate(oldLine.gameObject);
                var oldVisual = root.transform.Find("Visual");
                if (oldVisual != null) Object.DestroyImmediate(oldVisual.gameObject);
                var oldBones = root.transform.Find("Bones");
                if (oldBones != null) Object.DestroyImmediate(oldBones.gameObject);
                var oldBend = root.GetComponent<RopeBendVisual>();
                if (oldBend != null) Object.DestroyImmediate(oldBend);

                float ropeLength = new SerializedObject(anchor).FindProperty("length").floatValue;
                if (ropeLength < 0.5f) ropeLength = 5f;
                float seg = ropeLength / (BoneCount - 1);

                var bonesRoot = new GameObject("Bones").transform;
                bonesRoot.SetParent(root.transform, false);
                var bones = new Transform[BoneCount];
                for (int i = 0; i < BoneCount; i++)
                {
                    var bone = new GameObject($"Bone_{i:00}").transform;
                    bone.SetParent(bonesRoot, false);
                    bone.localPosition = new Vector3(0f, -seg * i, 0f);
                    bones[i] = bone;
                }
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                var smr = visual.AddComponent<SkinnedMeshRenderer>();
                var mesh = BuildTubeMesh(bones, visual.transform, seg);
                smr.sharedMesh = mesh;
                smr.sharedMaterial = mat;
                smr.bones = bones;
                smr.rootBone = root.transform;
                smr.localBounds = new Bounds(new Vector3(0f, -ropeLength * 0.5f, 0f), new Vector3(2f * ropeLength + 1f, ropeLength + 1f, 2f * ropeLength + 1f));
                smr.updateWhenOffscreen = false;
                smr.quality = SkinQuality.Bone1;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.receiveShadows = false;

                var bend = root.AddComponent<RopeBendVisual>();
                var bso = new SerializedObject(bend);
                bso.FindProperty("skinned").objectReferenceValue = smr;
                var bp = bso.FindProperty("bones");
                bp.arraySize = BoneCount;
                for (int i = 0; i < BoneCount; i++) bp.GetArrayElementAtIndex(i).objectReferenceValue = bones[i];
                bso.ApplyModifiedPropertiesWithoutUndo();

                var so = new SerializedObject(anchor);
                so.FindProperty("bendVisual").objectReferenceValue = bend;
                so.FindProperty("line").objectReferenceValue = null;
                so.FindProperty("config").objectReferenceValue = cfg;
                if (!exists) so.FindProperty("length").floatValue = 5f;
                so.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, RopePrefabPath);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        // Tube along -Y: one ring per bone (weight 1), closed bottom, UV v tiles along the length (metersPerRepeat = 2 x circumference), seam duplicated.
        static Mesh BuildTubeMesh(Transform[] bones, Transform renderTransform, float seg)
        {
            int rings = bones.Length, ring = RadialSegments + 1;
            var verts = new Vector3[rings * ring + 1 + RadialSegments];
            var normals = new Vector3[verts.Length];
            var tangents = new Vector4[verts.Length];
            var uvs = new Vector2[verts.Length];
            var weights = new BoneWeight[verts.Length];
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < ring; j++)
                {
                    float a = j / (float)RadialSegments * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    int v = i * ring + j;
                    verts[v] = new Vector3(0f, -seg * i, 0f) + n * RopeRadius;
                    normals[v] = n;
                    uvs[v] = new Vector2(j / (float)RadialSegments, seg * i / MetersPerRepeat);
                    tangents[v] = new Vector4(-Mathf.Sin(a), 0f, Mathf.Cos(a), 1f);
                    weights[v] = new BoneWeight { boneIndex0 = i, weight0 = 1f };
                }
            for (int i = 0; i < rings - 1; i++)
                for (int j = 0; j < RadialSegments; j++)
                {
                    int v00 = i * ring + j, v01 = v00 + 1, v10 = (i + 1) * ring + j, v11 = v10 + 1;
                    tris.Add(v00); tris.Add(v01); tris.Add(v10);
                    tris.Add(v01); tris.Add(v11); tris.Add(v10);
                }
            // bottom cap (own vertices, normal down)
            int capCenter = rings * ring;
            int last = rings - 1;
            verts[capCenter] = new Vector3(0f, -seg * last, 0f);
            normals[capCenter] = Vector3.down;
            uvs[capCenter] = new Vector2(0.5f, seg * last / MetersPerRepeat);
            tangents[capCenter] = new Vector4(1f, 0f, 0f, 1f);
            weights[capCenter] = new BoneWeight { boneIndex0 = last, weight0 = 1f };
            for (int j = 0; j < RadialSegments; j++)
            {
                int v = capCenter + 1 + j;
                float a = j / (float)RadialSegments * Mathf.PI * 2f;
                verts[v] = verts[capCenter] + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * RopeRadius;
                normals[v] = Vector3.down;
                uvs[v] = new Vector2(j / (float)RadialSegments, seg * last / MetersPerRepeat);
                tangents[v] = new Vector4(1f, 0f, 0f, 1f);
                weights[v] = new BoneWeight { boneIndex0 = last, weight0 = 1f };
            }
            for (int j = 0; j < RadialSegments; j++)
            {
                int a0 = capCenter + 1 + j, a1 = capCenter + 1 + (j + 1) % RadialSegments;
                tris.Add(capCenter); tris.Add(a0); tris.Add(a1);
            }
            var bind = new Matrix4x4[rings];
            for (int i = 0; i < rings; i++) bind[i] = bones[i].worldToLocalMatrix * renderTransform.localToWorldMatrix;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = "RopeTube" }; else mesh.Clear();
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, MeshPath); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static string AddModuleToPlayerPrefab(RopeSwingConfig cfg)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var module = root.GetComponent<PlayerRopeSwing>();
                bool added = module == null;
                if (module == null) module = root.AddComponent<PlayerRopeSwing>();
                var so = new SerializedObject(module);
                so.FindProperty("config").objectReferenceValue = cfg;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return added ? "PlayerRopeSwing added" : "PlayerRopeSwing already present (config reassigned)";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ---- RopeDev scene --------------------------------------------------------------------

        public static string BuildDevScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return $"ABORT: scene '{SceneManager.GetSceneAt(i).name}' has unsaved changes.";
            var ropePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RopePrefabPath);
            if (ropePrefab == null) return "ABORT: Rope.prefab missing; run Build Rope Assets first.";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceScene) == null) return "ABORT: CharacterTest.unity missing.";

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DevScenePath) != null) AssetDatabase.DeleteAsset(DevScenePath);
            if (!AssetDatabase.CopyAsset(SourceScene, DevScenePath)) return "ABORT: could not copy CharacterTest.unity";
            Scene scene = EditorSceneManager.OpenScene(DevScenePath, OpenSceneMode.Single);

            foreach (var name in new[] { "Greybox", "LedgeTestCourse", "FootIKTestCourse" })
            {
                var go = GameObject.Find(name);
                if (go != null) Object.DestroyImmediate(go);
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Prefabs/PlayerTestGreyMaterial.mat");
            var matAlt = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Prefabs/PlayerTestGreyAltMaterial.mat");
            var course = new GameObject("RopeCourse").transform;

            // Platforms (top at y = 0). A start; B after the single rope; C after the chain; D after the staircase.
            Box(course, mat, "Platform A start (z -4..4)", new Vector3(0, -0.5f, 0), new Vector3(8, 1, 8));
            Box(course, mat, "Platform B (z 11..17)", new Vector3(0, -0.5f, 14), new Vector3(8, 1, 6));
            Box(course, mat, "Platform C (z 36..46)", new Vector3(0, -0.5f, 41), new Vector3(8, 1, 10));
            Box(course, mat, "Platform D (z 66..74)", new Vector3(0, -0.5f, 70), new Vector3(8, 1, 8));
            Box(course, matAlt, "Pit floor (y -6)", new Vector3(0, -6.5f, 36), new Vector3(30, 1, 110));
            // Beams that hold the anchors (visual only, no collision).
            var ropes = new GameObject("Ropes").transform;
            ropes.SetParent(course, false);
            // Single rope.
            Rope(ropes, ropePrefab, "Rope Single", new Vector3(0, 7.5f, 7f), 5f);
            // 3-rope chain at one height, 6 m apart.
            for (int i = 0; i < 3; i++) Rope(ropes, ropePrefab, $"Rope Chain {i + 1}", new Vector3(0, 7.5f, 20f + 6f * i), 5f);
            // 3-rope staircase: each anchor 1.5 m higher, 6 m apart.
            for (int i = 0; i < 3; i++) Rope(ropes, ropePrefab, $"Rope Stair {i + 1}", new Vector3(0, 7.5f + 1.5f * i, 49f + 6f * i), 5f);

            // Pit recovery: a trigger just above the pit floor returns the player to the start.
            var respawn = new GameObject("Respawn Point").transform;
            respawn.SetParent(course, false);
            respawn.position = new Vector3(0, 0.05f, 0);
            var volume = new GameObject("Pit Respawn Volume");
            volume.transform.SetParent(course, false);
            volume.transform.position = new Vector3(0, -5.5f, 36);
            var box = volume.AddComponent<BoxCollider>();
            box.size = new Vector3(40, 1.2f, 120);
            box.isTrigger = true;
            var rv = volume.AddComponent<RopeRespawnVolume>();
            var so = new SerializedObject(rv);
            so.FindProperty("respawnPoint").objectReferenceValue = respawn;
            so.ApplyModifiedPropertiesWithoutUndo();

            var player = GameObject.Find("Player");
            if (player != null)
            {
                var swing = player.GetComponent<PlayerRopeSwing>();
                if (swing == null) return "ABORT: Player in the copied scene has no PlayerRopeSwing (is Player.prefab updated and the scene instance not overridden?).";
                player.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 0f), Quaternion.identity);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, DevScenePath);
            return saved ? $"OK: saved {DevScenePath}" : "FAILED to save RopeDev";
        }

        static void Rope(Transform parent, GameObject prefab, string name, Vector3 anchor, float length)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.position = anchor;
            var so = new SerializedObject(go.GetComponent<RopeAnchor>());
            so.FindProperty("length").floatValue = length;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Box(Transform parent, Material m, string name, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
    }
}
