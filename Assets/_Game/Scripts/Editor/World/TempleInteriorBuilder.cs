using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameJam.Editor
{
    /// <summary>
    /// TEMPLE-INT-001. Turns the Blender temple interior exports (SourceArt/Blender/TempleInteriors.blend, scripts/ti_build.py) into prefabs and
    /// places them. Re-runnable.
    /// 1) Import Assets And Build Prefabs: texture import (base colour sRGB, normal maps as Normal Map), URP Lit materials, FBX import with the
    ///    materials remapped, then prefab variants: *_Struct gets a MeshCollider, *_Col is collider only, *_Visual has no collider, *_Glow casts no
    ///    shadow. Marker empties become gameplay: HAZARD_* = WaterHazard (Gap) trigger sized by the empty's scale, CHECK_n = Checkpoint,
    ///    EXIT / EXIT_BACK / ENTER = TempleTeleporter trigger, LIGHT_n = warm point light, SPAWN / CHECK / RETURN face their *_Fwd marker.
    ///    ROPE_n get the existing Rope.prefab (swing-only, length from the anchor height over the chasm hazard).
    /// 2) Place In Open Scene: interiors far outside the map (beyond the 800 m far clip) and an entrance trigger in the summit shrine of every
    ///    exterior temple model already in the scene (SM_JungleTemple -> Small, SM_JungleTemple2 x4 -> Medium, SM_JungleTemple3 -> Large).
    ///    The interiors do not fit inside the models; the shrine teleports her in, and the interior exits send her back to the top of the
    ///    stairs of the temple she entered (TempleInterior remembers it). PF_TempleDoorway is an optional kit piece, not placed.
    /// </summary>
    public static class TempleInteriorBuilder
    {
        const string TexDir = "Assets/_Game/Art/Textures/TempleInteriors";
        const string MatDir = "Assets/_Game/Art/Materials/TempleInteriors";
        const string ModelDir = "Assets/_Game/Art/Models/TempleInteriors";
        const string PrefabDir = "Assets/_Game/Prefabs/TempleInteriors";
        static readonly string[] TexMats = { "Limestone", "RunWall", "Floor", "Trim", "Mossy", "Foundation", "Iron", "Terracotta", "RootBark" };

        public static readonly (string size, string placeholder, string pathEnd, Vector3 interiorPos)[] Temples =
        {
            ("Small",  "Temple_Small_PlaceholderCube_10m",  "Path_1_Start_To_Small_Temple_End",     new Vector3(1200f, 0f, 0f)),
            ("Medium", "Temple_Medium_PlaceholderCube_16m", "Path_3_Mountain_To_Medium_Temple_End", new Vector3(1400f, 0f, 0f)),
            ("Large",  "Temple_Big_PlaceholderCube_26m",    "Path_4_Medium_To_Big_Temple_End",      new Vector3(1650f, 0f, 0f)),
        };

        [MenuItem("GameJam/World/Temple Interiors/1 Import Assets And Build Prefabs")]
        static void MenuBuild() => Debug.Log(BuildAssets());

        [MenuItem("GameJam/World/Temple Interiors/2 Place In Open Scene")]
        static void MenuPlace() => Debug.Log(PlaceInScene());

        // ------------------------------------------------------------------ assets
        public static string BuildAssets()
        {
            var log = new StringBuilder();
            Directory.CreateDirectory(MatDir); Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh();

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                bool normal = p.EndsWith("_Normal.png");
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !normal;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }

            var mats = new Dictionary<string, Material>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (string n in TexMats)
            {
                Material m = GetOrCreateMat($"M_Temple{n}", lit);
                var bc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_Temple{n}_BaseColor.png");
                var nm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_Temple{n}_Normal.png");
                m.SetTexture("_BaseMap", bc); m.SetTexture("_MainTex", bc);
                m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
                bool iron = n == "Iron";
                m.SetFloat("_Metallic", iron ? 0.6f : 0f);
                m.SetFloat("_Smoothness", iron ? 0.45f : n == "Terracotta" ? 0.25f : 0.12f); // roughness 0.85 -> smoothness ~0.15
                m.SetFloat("_EnvironmentReflections", 1f);
                EditorUtility.SetDirty(m);
                mats[m.name] = m;
            }
            Material glow = GetOrCreateMat("M_TempleDoorGlow", unlit);
            glow.SetColor("_BaseColor", new Color(1f, 0.87f, 0.64f, 1f));
            EditorUtility.SetDirty(glow);
            mats[glow.name] = glow;
            AssetDatabase.SaveAssets();
            log.AppendLine($"materials {mats.Count}");

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var mi = (ModelImporter)AssetImporter.GetAtPath(p);
                mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = true;
                mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.importCameras = false; mi.importLights = false; mi.addCollider = false;
                mi.importNormals = ModelImporterNormals.Import; mi.isReadable = false;
                mi.generateSecondaryUV = false; mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                mi.SaveAndReimport();
            }

            log.AppendLine(BuildPrefab("SM_TempleInterior_Small", "PF_TempleInterior_Small", 16f));
            log.AppendLine(BuildPrefab("SM_TempleInterior_Medium", "PF_TempleInterior_Medium", 22f));
            log.AppendLine(BuildPrefab("SM_TempleInterior_Large", "PF_TempleInterior_Large", 30f));
            log.AppendLine(BuildPrefab("SM_TempleDoorway", "PF_TempleDoorway", 0f));
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static Material GetOrCreateMat(string name, Shader shader)
        {
            string p = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, p); }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>Marker key: the part of a node name after the temple prefix ("Small_CHECK_1" -> "CHECK_1").</summary>
        static string Key(string n) { int i = n.IndexOf('_'); return i < 0 ? n : n.Substring(i + 1); }

        static string BuildPrefab(string model, string prefab, float lightRange)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.fbx");
            if (src == null) return $"{model}: model missing";
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            inst.name = prefab;
            int colliders = 0, hazards = 0, checks = 0, teleports = 0, lights = 0, ropes = 0, tris = 0;
            var all = inst.GetComponentsInChildren<Transform>(true).ToList();
            Transform Find(string name) => all.FirstOrDefault(t => t.name == name);
            var ropeMarks = new List<Transform>(); var ropeLog = new StringBuilder();
            foreach (Transform t in all)
            {
                if (t == inst.transform) continue;
                GameObject go = t.gameObject; string n = t.name; string k = Key(n);
                var mf = go.GetComponent<MeshFilter>(); var mr = go.GetComponent<MeshRenderer>();
                if (mf != null) tris += mf.sharedMesh.triangles.Length / 3;
                if (n.EndsWith("_Struct") || n.EndsWith("_Col"))
                {
                    var mc = GetOrAdd<MeshCollider>(go);
                    mc.sharedMesh = mf.sharedMesh; colliders++;
                    if (n.EndsWith("_Col") && mr != null) Object.DestroyImmediate(mr);
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                }
                else if (n.EndsWith("_Visual"))
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                else if (n.EndsWith("_Glow") && mr != null) { mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }
                else if (k.StartsWith("HAZARD_"))
                {
                    var box = Trigger(go, Vector3.one * 2f, Vector3.zero);
                    var hz = GetOrAdd<WaterHazard>(go);
                    var so = new SerializedObject(hz);
                    so.FindProperty("kind").enumValueIndex = (int)WaterHazard.Kind.Gap;
                    so.FindProperty("damage").floatValue = k.Contains("Spikes") ? 20f : 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    hazards++;
                }
                else if (k.StartsWith("CHECK_") && !k.EndsWith("_Fwd"))
                {
                    Face(t, Find(n + "_Fwd"));
                    Trigger(go, new Vector3(5f, 3f, 3f), new Vector3(0f, 1.5f, 0f));
                    if (go.GetComponent<Checkpoint>() == null) go.AddComponent<Checkpoint>();
                    checks++;
                }
                else if (k == "SPAWN" || k == "RETURN") Face(t, Find(n + "_Fwd"));
                else if (k == "EXIT" || k == "EXIT_BACK" || k == "ENTER")
                {
                    Trigger(go, Vector3.one * 2f, Vector3.zero);
                    GetOrAdd<TempleTeleporter>(go).ReturnToEntrance = k != "ENTER";
                    teleports++;
                }
                else if (k.StartsWith("LIGHT_"))
                {
                    var l = GetOrAdd<Light>(go);
                    l.type = LightType.Point; l.range = lightRange; l.intensity = 2.2f;
                    l.color = new Color(1f, 0.82f, 0.6f); l.shadows = LightShadows.None;
                    lights++;
                }
                else if (k.StartsWith("ROPE_") && !k.EndsWith("_Fwd")) ropeMarks.Add(t);
            }
            // Ropes (JAM-071): the existing Rope.prefab hangs from each iron ring. Swing-only like the river rope (climbable off), so W/S
            // pumps it. Length: at most 12 m (the river rope), and the hanging grip stays well above the chasm's Gap hazard.
            var ropePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RopeAssetBuilder.RopePrefabPath);
            foreach (Transform t in ropeMarks)
            {
                for (int c = t.childCount - 1; c >= 0; c--) Object.DestroyImmediate(t.GetChild(c).gameObject);
                if (ropePrefab == null) continue;
                float hazardTop = float.NegativeInfinity;
                foreach (Transform h in all.Where(h => Key(h.name).StartsWith("HAZARD_")))
                {
                    Vector3 hc = h.position, he = h.lossyScale; he = new Vector3(Mathf.Abs(he.x), Mathf.Abs(he.y), Mathf.Abs(he.z)); // trigger = 2 x scale
                    if (Mathf.Abs(t.position.x - hc.x) < he.x && Mathf.Abs(t.position.z - hc.z) < he.z) hazardTop = Mathf.Max(hazardTop, hc.y + he.y);
                }
                float length = Mathf.Min(12f, t.position.y - hazardTop - 4.5f);
                var rope = (GameObject)PrefabUtility.InstantiatePrefab(ropePrefab, t);
                rope.name = "Rope";
                rope.transform.SetPositionAndRotation(t.position, Quaternion.identity);
                var so = new SerializedObject(rope.GetComponent<RopeAnchor>());
                so.FindProperty("length").floatValue = length;
                so.FindProperty("climbable").boolValue = false;
                so.FindProperty("swingable").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                ropeLog.Append($" {Key(t.name)} {length:F1} m (end {t.position.y - length:F2}, hazard top {hazardTop:F2});");
                ropes++;
            }
            if (prefab.Contains("Interior")) GetOrAdd<TempleInterior>(inst);
            string path = $"{PrefabDir}/{prefab}.prefab";
            PrefabUtility.SaveAsPrefabAsset(inst, path);
            Object.DestroyImmediate(inst);
            return $"{prefab}: tris {tris}, mesh colliders {colliders}, hazards {hazards}, checkpoints {checks}, teleports {teleports}, lights {lights}, ropes {ropes}{ropeLog}";
        }

        static T GetOrAdd<T>(GameObject go) where T : Component { T c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }

        static BoxCollider Trigger(GameObject go, Vector3 size, Vector3 center)
        {
            var box = GetOrAdd<BoxCollider>(go);
            box.isTrigger = true; box.size = size; box.center = center;
            return box;
        }

        static void Face(Transform t, Transform fwd)
        {
            if (fwd == null) return;
            Vector3 d = fwd.position - t.position; d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        // ------------------------------------------------------------------ scene
        /// <summary>Exterior temple model -> interior size. The interiors do not have to fit inside the models: walking into the shrine
        /// at the top of each temple's stairs teleports the player to its interior.</summary>
        static string SizeFor(string name) =>
            name.StartsWith("SM_JungleTemple3") ? "Large" : name.StartsWith("SM_JungleTemple2") ? "Medium" : name.StartsWith("SM_JungleTemple") ? "Small" : null;

        public static string PlaceInScene()
        {
            var log = new StringBuilder();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            GameObject interiorsRoot = GetRoot("TempleInteriors"), entrancesRoot = GetRoot("TempleEntrances");
            Physics.SyncTransforms();
            var interiors = new Dictionary<string, GameObject>();
            foreach (var (size, _, _, interiorPos) in Temples)
            {
                var interiorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_TempleInterior_{size}.prefab");
                var interior = (GameObject)PrefabUtility.InstantiatePrefab(interiorPrefab, scene);
                interior.name = $"TempleInterior_{size}";
                interior.transform.SetParent(interiorsRoot.transform, false);
                interior.transform.SetPositionAndRotation(interiorPos, Quaternion.identity);
                interiors[size] = interior;
            }
            var temples = scene.GetRootGameObjects().Where(g => g.activeInHierarchy && SizeFor(g.name) != null).OrderBy(g => g.name).ToList();
            foreach (GameObject temple in temples)
            {
                string size = SizeFor(temple.name);
                GameObject interior = interiors[size];
                var rs = temple.GetComponentsInChildren<Renderer>(); Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                Quaternion yaw = Quaternion.Euler(0f, temple.transform.eulerAngles.y, 0f);
                Vector3 fwd = yaw * Vector3.forward;

                // Shrine passage: highest band near the summit where horizontal rays pass straight through the model.
                float passageY = float.NaN;
                for (float y = b.max.y - 0.5f; y > b.max.y - 14f && y > b.min.y + 1f; y -= 0.25f)
                    if (PassesThrough(temple, b, y, yaw)) { passageY = y; break; }
                Vector3 c = new Vector3(b.center.x, b.max.y + 1f, b.center.z);
                // Summit platform height: the shrine sill when there is a passage, else the floor just outside the shrine.
                float floorY;
                if (!float.IsNaN(passageY))
                {
                    float sill = passageY;
                    while (sill - 0.1f > b.min.y && PassesThrough(temple, b, sill - 0.1f, yaw)) sill -= 0.1f;
                    floorY = sill - 0.5f;
                }
                else floorY = float.NaN;
                // Shrine half-width: walk out along the stairs until the surface drops to the platform.
                float shrineR = 0f, platformY = float.NaN;
                for (float r = 0.5f; r < b.extents.x; r += 0.25f)
                {
                    float h = DownTo(temple, c + fwd * r, b.min.y);
                    if (float.IsNaN(floorY) ? h < b.max.y - 1.0f : h <= floorY + 0.6f) { shrineR = r; platformY = h; break; }
                }
                if (float.IsNaN(floorY)) floorY = platformY;
                floorY = Mathf.Min(floorY, platformY);
                // The whole shrine plus 0.8 m around it is the entrance: reaching the shrine at the top of the stairs sends her in
                // (the shrine passages are lower than the 1.3x player, so she cannot walk inside them).
                float half = shrineR + 0.8f;
                Vector3 triggerSize = new Vector3(half * 2f, 4f, half * 2f);
                var entrance = new GameObject($"TempleEntrance_{size}_{temple.name}");
                entrance.transform.SetParent(entrancesRoot.transform, false);
                entrance.transform.SetPositionAndRotation(new Vector3(b.center.x, floorY - 0.3f, b.center.z), yaw);
                var trigger = new GameObject("Trigger");
                trigger.transform.SetParent(entrance.transform, false);
                var box = trigger.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = triggerSize; box.center = new Vector3(0f, triggerSize.y * 0.5f, 0f);

                // Return point: 2 m outside the trigger on the main (forward) stairs, facing down them.
                Vector3 rp = c + fwd * (half + 2.0f);
                rp.y = DownTo(temple, rp, floorY);
                var ret = new GameObject("Return");
                ret.transform.SetParent(entrance.transform, false);
                ret.transform.SetPositionAndRotation(rp, Quaternion.LookRotation(fwd, Vector3.up));

                var tp = trigger.AddComponent<TempleTeleporter>();
                tp.Destination = Child(interior.transform, "SPAWN");
                tp.ReturnPoint = ret.transform;
                var ti = interior.GetComponent<TempleInterior>();
                if (ti.DefaultReturn == null) { ti.DefaultReturn = ret.transform; PrefabUtility.RecordPrefabInstancePropertyModifications(ti); }
                log.AppendLine($"{temple.name} -> {size}: trigger base {trigger.transform.position} size {triggerSize} (platform {floorY - b.min.y:F1} m up, shrine half-width {shrineR:F2}), return {rp} ({rp.y - b.min.y:F1} m up)");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return log.ToString();
        }

        /// <summary>True when rays along both of the temple's axes pass through its centre at height y without hitting it.</summary>
        static bool PassesThrough(GameObject temple, Bounds b, float y, Quaternion yaw)
        {
            int open = 0;
            foreach (Vector3 axis in new[] { Vector3.forward, Vector3.right })
            {
                Vector3 dir = yaw * axis; float R = b.extents.magnitude + 2f;
                Vector3 o = new Vector3(b.center.x, y, b.center.z) + dir * R;
                if (!Physics.RaycastAll(o, -dir, 2f * R, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(temple.transform))) open++;
            }
            return open > 0;
        }

        static float DownTo(GameObject temple, Vector3 p, float fallback)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, p.y + 0.5f, p.z), Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => h.collider.transform.IsChildOf(temple.transform)).OrderBy(h => h.distance).ToArray();
            return hits.Length > 0 ? hits[0].point.y : fallback;
        }

        [MenuItem("GameJam/World/Temple Interiors/3 Texture Exterior Temples In Open Scene")]
        static void MenuTexture() => Debug.Log(TextureExteriors());

        /// <summary>
        /// The concept map uses the raw SM_JungleTemple* FBX instances, whose importer imports no materials (JungleTempleAsset assigns them on
        /// the PF_JungleTemple* prefabs only), so they rendered with the URP default grey Lit. Assign the existing textured materials
        /// (4096 BaseColor / Normal / MetallicAOSmooth atlases) to every instance in the open scene and save it.
        /// </summary>
        public static string TextureExteriors()
        {
            var log = new StringBuilder();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach (GameObject temple in scene.GetRootGameObjects().Where(g => SizeFor(g.name) != null))
            {
                string matName = temple.name.StartsWith("SM_JungleTemple3") ? "M_JungleTemple3" : temple.name.StartsWith("SM_JungleTemple2") ? "M_JungleTemple2" : "M_JungleTemple";
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Art/Materials/{matName}.mat");
                foreach (var r in temple.GetComponentsInChildren<MeshRenderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }
                log.AppendLine($"{temple.name}: {matName}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return log.ToString();
        }

        static GameObject GetRoot(string name)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var go = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (go != null) Object.DestroyImmediate(go);
            go = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        static Transform Child(Transform root, string key) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != root && Key(t.name) == key);

        static float GroundY(Vector3 p, GameObject ignore, float fallback)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 40f, Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!(h.collider is TerrainCollider)) continue; // terrain only: trees and rocks must not lift the doorway
                if (h.point.y > best) best = h.point.y;
            }
            return float.IsNegativeInfinity(best) ? fallback : best;
        }
    }
}
