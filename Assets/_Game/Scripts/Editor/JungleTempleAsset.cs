// ENV-TEMPLE-001/002/003 Jungle Temples PROP-KNIFE-001 Jungle Knife and CHR-GOLEM-001 Rock Golem (animated), CHR-MONKEY-001 Monkey Enemy (animated): import settings, URP Lit material, prefab and verification captures.
// Owner: modeller (editor-only). Touches only the paths below; never edits open scenes.
// Runs automatically once after the FBX changes (on the next editor refresh), or via
// Tools/Jungle Temple/Build Prefab and Verify. Batch: -executeMethod GameJam.Editor.JungleTempleAsset.BuildAndVerify
// Results: SourceArt/References/ENV-TEMPLE-001/unity_verify.json and unity_*.png; log lines prefixed TEMPLE_RESULT.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GameJam.Editor
{
    [InitializeOnLoad]
    public static class JungleTempleAsset
    {
        // One entry per temple asset. Verify=false builds import settings, material and prefab only.
        sealed class Cfg
        {
            public string Id, Name, Folder; public bool Verify;
            public string PrefabFolder = "Environment";   // under Assets/_Game/Prefabs
            public bool BoxCollider;                     // props: simple box instead of a mesh collider
            public bool Character;                       // rigid-segment creature: axis-baked hierarchy, root capsule, not static
            public float CapsuleRadius = 0.5f, CapsuleHeight = 2f;
            public bool Skinned;                         // armature + skinned mesh: Generic rig, no lightmap UV
            public Clip[] Clips;                         // animated: Generic rig, one FBX take split into these clips + Animator Controller
            public string MoveState = "Walk", MoveParam = "Walking";   // locomotion state and its bool in the generated controller
            public string ControllerPath => $"Assets/_Game/Art/Animations/{Folder}/AC_{Name}.controller";
            public string ModelPath => $"Assets/_Game/Art/Models/{Folder}/SM_{Name}.fbx";
            public string TexDir => $"Assets/_Game/Art/Textures/{Folder}";
            public string BaseColorPath => $"{TexDir}/T_{Name}_BaseColor.png";
            public string NormalPath => $"{TexDir}/T_{Name}_Normal.png";
            public string MaskPath => $"{TexDir}/T_{Name}_MetallicAOSmooth.png";   // R metallic, G occlusion, A smoothness
            public string MaterialPath => $"Assets/_Game/Art/Materials/M_{Name}.mat";
            public string PrefabPath => $"Assets/_Game/Prefabs/{PrefabFolder}/PF_{Name}.prefab";
        }
        sealed class Clip { public string Name; public int First, Last; public bool Loop; }
        // CHR-GOLEM-001 take frames (30 fps) from SourceArt/Blender/scripts/rg_animate.py; Attack impact at frame 344 (t = 1.13 s).
        static readonly Clip[] GolemClips =
        {
            new Clip { Name = "Startup", First = 1, Last = 130 },
            new Clip { Name = "Idle", First = 140, Last = 230, Loop = true },
            new Clip { Name = "Walk", First = 240, Last = 300, Loop = true },
            new Clip { Name = "Attack", First = 310, Last = 380 },
        };
        // CHR-MONKEY-001 take frames (30 fps) from SourceArt/Blender/scripts/me_animate.py; Run is in place at 2.0 m/s; Attack impact at frame 119 (t = 0.633 s).
        static readonly Clip[] MonkeyClips =
        {
            new Clip { Name = "Idle", First = 1, Last = 61, Loop = true },
            new Clip { Name = "Run", First = 70, Last = 88, Loop = true },
            new Clip { Name = "Attack", First = 100, Last = 130 },
        };
        static readonly Cfg[] Assets =
        {
            new Cfg { Id = "ENV-TEMPLE-001", Name = "JungleTemple", Folder = "JungleTemple", Verify = true },
            new Cfg { Id = "ENV-TEMPLE-002", Name = "JungleTemple2", Folder = "JungleTemple2", Verify = false },
            new Cfg { Id = "ENV-TEMPLE-003", Name = "JungleTemple3", Folder = "JungleTemple3", Verify = false },
            new Cfg { Id = "PROP-KNIFE-001", Name = "JungleKnife", Folder = "JungleKnife", Verify = false, PrefabFolder = "Props", BoxCollider = true },
            new Cfg { Id = "CHR-GOLEM-001", Name = "RockGolem", Folder = "RockGolem", Verify = false, PrefabFolder = "Characters", Character = true, CapsuleRadius = 2.2f, CapsuleHeight = 10.7f, Clips = GolemClips },
            new Cfg { Id = "CHR-MONKEY-001", Name = "MonkeyEnemy", Folder = "MonkeyEnemy", Verify = false, PrefabFolder = "Characters", Character = true, Skinned = true, CapsuleRadius = 0.3f, CapsuleHeight = 1.24f, Clips = MonkeyClips, MoveState = "Run", MoveParam = "Running" },
        };
        const string PrefabDir = "Assets/_Game/Prefabs/Environment";
        const string OutDir = "SourceArt/References/ENV-TEMPLE-001";
        const string ReportPath = OutDir + "/unity_verify.json";
        // compatibility aliases used by Verify() (temple 1)
        static string ModelPath => Assets[0].ModelPath;
        static string BaseColorPath => Assets[0].BaseColorPath;
        static string NormalPath => Assets[0].NormalPath;
        static string MaskPath => Assets[0].MaskPath;
        static string MaterialPath => Assets[0].MaterialPath;
        static string PrefabPath => Assets[0].PrefabPath;

        // Player metrics shared with JungleMapBuilder (r 0.4, h 1.8, step 0.3, skin 0.08).
        const float PlayerRadius = 0.4f, PlayerHeight = 1.8f;
        const float PassageFloor = 7.23f;

        static JungleTempleAsset()
        {
            EditorApplication.delayCall += AutoRun;
        }

        static void AutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
            foreach (var c in Assets)
            {
                if (!File.Exists(c.ModelPath) || AssetDatabase.LoadAssetAtPath<GameObject>(c.ModelPath) == null) continue;
                string stamp = c.Verify ? ReportPath : c.PrefabPath;
                if (File.Exists(stamp) && File.GetLastWriteTimeUtc(stamp) >= File.GetLastWriteTimeUtc(c.ModelPath)) continue;
                Build(c);
            }
        }

        [MenuItem("Tools/Jungle Temple/Build Prefab and Verify")]
        public static void BuildAndVerify()
        {
            foreach (var c in Assets) Build(c);
        }

        static void Build(Cfg c)
        {
            ApplyImportSettings(c);
            var mat = BuildMaterial(c);
            BuildPrefab(c, mat);
            if (c.Verify) Verify();
            Debug.Log($"TEMPLE_RESULT {c.Id} prefab {c.PrefabPath}");
        }

        // ---------- import settings (only this asset's files; idempotent) ----------
        static void ApplyImportSettings(Cfg c)
        {
            var changed = new List<AssetImporter>();
            if (AssetImporter.GetAtPath(c.ModelPath) is ModelImporter mi)
            {
                bool d = false;
                void Set<T>(T cur, T want, System.Action<T> set) { if (!EqualityComparer<T>.Default.Equals(cur, want)) { set(want); d = true; } }
                Set(mi.globalScale, 1f, v => mi.globalScale = v);
                Set(mi.bakeAxisConversion, c.Character, v => mi.bakeAxisConversion = v);   // hierarchy exported without baked space transform
                Set(mi.useFileScale, true, v => mi.useFileScale = v);
                Set(mi.materialImportMode, ModelImporterMaterialImportMode.None, v => mi.materialImportMode = v);
                Set(mi.importNormals, ModelImporterNormals.Import, v => mi.importNormals = v);
                Set(mi.importTangents, ModelImporterTangents.CalculateMikk, v => mi.importTangents = v);
                Set(mi.generateSecondaryUV, !c.Skinned, v => mi.generateSecondaryUV = v);   // lightmap UV2 (static meshes only)
                Set(mi.isReadable, false, v => mi.isReadable = v);
                Set(mi.addCollider, false, v => mi.addCollider = v);                  // the prefab owns the MeshCollider
                bool anim = c.Clips != null;
                Set(mi.importAnimation, anim, v => mi.importAnimation = v);
                Set(mi.animationType, (c.Skinned || anim) ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None, v => mi.animationType = v);
                if (anim)
                {
                    Set(mi.avatarSetup, ModelImporterAvatarSetup.CreateFromThisModel, v => mi.avatarSetup = v);
                    Set(mi.motionNodeName, "", v => mi.motionNodeName = v);                       // in place: no root motion
                    Set(mi.animationCompression, ModelImporterAnimationCompression.KeyframeReduction, v => mi.animationCompression = v);
                    Set(mi.resampleCurves, true, v => mi.resampleCurves = v);                       // per-frame keys -> quaternion, no Euler flips
                    var cur = mi.clipAnimations;
                    bool same = cur != null && cur.Length == c.Clips.Length;
                    for (int i = 0; same && i < cur.Length; i++)
                        same = cur[i].name == c.Clips[i].Name && Mathf.Approximately(cur[i].firstFrame, c.Clips[i].First) &&
                               Mathf.Approximately(cur[i].lastFrame, c.Clips[i].Last) && cur[i].loopTime == c.Clips[i].Loop;
                    if (!same)
                    {
                        var take = mi.defaultClipAnimations.Length > 0 ? mi.defaultClipAnimations[0].takeName : "Scene";
                        var list = new ModelImporterClipAnimation[c.Clips.Length];
                        for (int i = 0; i < list.Length; i++)
                            list[i] = new ModelImporterClipAnimation
                            {
                                name = c.Clips[i].Name, takeName = take, firstFrame = c.Clips[i].First, lastFrame = c.Clips[i].Last,
                                loopTime = c.Clips[i].Loop, loopPose = false, lockRootRotation = true, lockRootHeightY = true, lockRootPositionXZ = true,
                                keepOriginalOrientation = true, keepOriginalPositionY = true, keepOriginalPositionXZ = true,
                                wrapMode = c.Clips[i].Loop ? WrapMode.Loop : WrapMode.Once,
                            };
                        mi.clipAnimations = list; d = true;
                    }
                }
                Set(mi.importCameras, false, v => mi.importCameras = v);
                Set(mi.importLights, false, v => mi.importLights = v);
                if (d) changed.Add(mi);
            }
            void Tex(string path, bool srgb, bool normal)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
                bool d = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; d = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; d = true; }
                if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; d = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; d = true; }
                if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; d = true; }
                if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; d = true; }   // unique atlas, padded islands
                if (d) changed.Add(ti);
            }
            Tex(c.BaseColorPath, true, false);
            Tex(c.NormalPath, false, true);
            Tex(c.MaskPath, false, false);
            if (changed.Count == 0) return;
            AssetDatabase.StartAssetEditing();
            try { foreach (var imp in changed) imp.SaveAndReimport(); }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        // ---------- URP Lit material ----------
        static Material BuildMaterial(Cfg c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(c.MaterialPath);
            if (mat == null) { mat = new Material(shader) { name = "M_" + c.Name }; AssetDatabase.CreateAsset(mat, c.MaterialPath); }
            else if (mat.shader != shader) mat.shader = shader;
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(c.BaseColorPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(c.NormalPath);
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(c.MaskPath);
            mat.SetFloat("_WorkflowMode", 1f);          // metallic
            mat.SetTexture("_BaseMap", baseTex); mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f);
            mat.SetTexture("_MetallicGlossMap", mask); mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 1f);             // multiplier on mask alpha
            mat.SetFloat("_SmoothnessTextureChannel", 0f);   // metallic alpha
            mat.SetTexture("_OcclusionMap", mask); mat.SetFloat("_OcclusionStrength", 1f);   // URP reads G
            void Kw(string k, bool on) { if (on) mat.EnableKeyword(k); else mat.DisableKeyword(k); }
            Kw("_NORMALMAP", nrm != null);
            Kw("_METALLICSPECGLOSSMAP", mask != null);
            Kw("_OCCLUSIONMAP", mask != null);
            Kw("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", false);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        // ---------- prefab: root at base centre, model child, MeshCollider, static ----------
        static void BuildPrefab(Cfg c, Material mat)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(c.ModelPath);
            if (!AssetDatabase.IsValidFolder("Assets/_Game/Prefabs/" + c.PrefabFolder)) AssetDatabase.CreateFolder("Assets/_Game/Prefabs", c.PrefabFolder);
            var root = new GameObject("PF_" + c.Name);
            try
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.transform.SetParent(root.transform, false);
                inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
                foreach (var sr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    sr.sharedMaterial = mat; sr.updateWhenOffscreen = false;
                }
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterial = mat;
                    var mf = r.GetComponent<MeshFilter>();
                    if (c.Character) continue;                       // one capsule on the root instead
                    if (c.BoxCollider)
                    {
                        var bc = r.GetComponent<BoxCollider>();
                        if (bc == null) bc = r.gameObject.AddComponent<BoxCollider>();
                        bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size;
                        continue;
                    }
                    var mc = r.GetComponent<MeshCollider>();
                    if (mc == null) mc = r.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh; mc.convex = false;
                }
                if (c.Clips != null)
                {
                    var anim = inst.GetComponent<Animator>();
                    if (anim == null) anim = inst.AddComponent<Animator>();
                    anim.runtimeAnimatorController = BuildController(c);
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }
                if (c.Character)
                {
                    var cap = root.AddComponent<CapsuleCollider>();
                    cap.direction = 1; cap.radius = c.CapsuleRadius; cap.height = c.CapsuleHeight; cap.center = new Vector3(0f, c.CapsuleHeight * 0.5f, 0f);
                }
                var flags = (c.BoxCollider || c.Character) ? 0 : StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                            StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
                PrefabUtility.SaveAsPrefabAsset(root, c.PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ---------- Animator Controller (created once; hand edits are kept on later runs) ----------
        // Golem: Startup (default, rock pile assembles) -> Idle <-> Walk (bool Walking); Attack (trigger) from Idle/Walk -> Idle.
        //        Dormant holds the pile pose (Startup clip at speed 0) until trigger Awaken: animator.Play("Dormant") at spawn for an ambush.
        // Monkey (no Startup clip): Idle (default) <-> Run (bool Running); Attack (trigger) from Idle/Run -> Idle.
        static UnityEditor.Animations.AnimatorController BuildController(Cfg c)
        {
            var existing = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(c.ControllerPath);
            if (existing != null) return existing;
            var dir = Path.GetDirectoryName(c.ControllerPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir)) { Directory.CreateDirectory(dir); AssetDatabase.Refresh(); }
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(c.ModelPath))
                if (o is AnimationClip ac && !ac.name.StartsWith("__preview__")) clips[ac.name] = ac;
            var ctl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(c.ControllerPath);
            bool startup0 = clips.ContainsKey("Startup");
            ctl.AddParameter(c.MoveParam, AnimatorControllerParameterType.Bool);
            ctl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            if (startup0) ctl.AddParameter("Awaken", AnimatorControllerParameterType.Trigger);
            var sm = ctl.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState S(string n, Vector3 pos)
            {
                var st = sm.AddState(n, pos); clips.TryGetValue(n, out var clip); st.motion = clip; return st;
            }
            var idle = S("Idle", new Vector3(300, 120, 0));
            var walk = S(c.MoveState, new Vector3(560, 120, 0));
            var attack = S("Attack", new Vector3(300, 240, 0));
            sm.defaultState = idle;
            UnityEditor.Animations.AnimatorStateTransition T(UnityEditor.Animations.AnimatorState a, UnityEditor.Animations.AnimatorState b, float dur, bool exit)
            {
                var t = a.AddTransition(b); t.hasExitTime = exit; t.exitTime = exit ? 1f : 0f; t.duration = dur; t.hasFixedDuration = true; return t;
            }
            if (startup0)
            {
                var startup = S("Startup", new Vector3(300, 0, 0));
                var dormant = sm.AddState("Dormant", new Vector3(40, 0, 0));
                clips.TryGetValue("Startup", out var su); dormant.motion = su; dormant.speed = 0f;
                sm.defaultState = startup;
                T(dormant, startup, 0f, false).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Awaken");
                T(startup, idle, 0.15f, true);
            }
            T(idle, walk, 0.2f, false).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, c.MoveParam);
            T(walk, idle, 0.2f, false).AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0, c.MoveParam);
            T(idle, attack, 0.12f, false).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Attack");
            T(walk, attack, 0.12f, false).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Attack");
            var back = attack.AddTransition(idle); back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.15f; back.hasFixedDuration = true;
            EditorUtility.SetDirty(ctl);
            AssetDatabase.SaveAssets();
            Debug.Log($"TEMPLE_RESULT {c.Id} controller {c.ControllerPath} clips {clips.Count}");
            return ctl;
        }

        // ---------- verification: measurements, walk-through test, captures ----------
        static void Verify()
        {
            Directory.CreateDirectory(OutDir);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var pru = new PreviewRenderUtility();
            var sb = new StringBuilder();
            try
            {
                var go = pru.InstantiatePrefabInScene(prefab);
                var rs = go.GetComponentsInChildren<MeshRenderer>();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                int tris = 0, subs = 0; var mats = new List<string>();
                foreach (var r in rs)
                {
                    var m = r.GetComponent<MeshFilter>().sharedMesh;
                    for (int s = 0; s < m.subMeshCount; s++) tris += (int)(m.GetIndexCount(s) / 3);
                    subs += m.subMeshCount;
                    foreach (var sm in r.sharedMaterials) mats.Add(sm ? $"{sm.name}|{sm.shader.name}|supported={sm.shader.isSupported}" : "null");
                }
                var mesh = rs[0].GetComponent<MeshFilter>().sharedMesh;
                var nImp = AssetImporter.GetAtPath(NormalPath) as TextureImporter;
                var mImp = AssetImporter.GetAtPath(MaskPath) as TextureImporter;
                var bImp = AssetImporter.GetAtPath(BaseColorPath) as TextureImporter;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

                // Walk-through: capsule sweep along both passages at stair-top level through the MeshCollider.
                var ps = pru.camera.scene.GetPhysicsScene();
                Physics.SyncTransforms();
                bool Sweep(Vector3 from, Vector3 dir, float dist)
                {
                    var p0 = from + Vector3.up * (PlayerRadius + 0.09f);
                    var p1 = from + Vector3.up * (PlayerHeight - PlayerRadius + 0.01f);
                    return !ps.CapsuleCast(p0, p1, PlayerRadius, dir, out _, dist);
                }
                var floor = new Vector3(0, PassageFloor, 0);
                bool passZ = Sweep(floor + new Vector3(0, 0, -4.5f), Vector3.forward, 9f);
                bool passX = Sweep(floor + new Vector3(-4.5f, 0, 0), Vector3.right, 9f);
                // control: a capsule pushed through a solid wall must hit (proves the collider is live in this scene)
                bool control = !Sweep(new Vector3(-1.9f, PassageFloor, -4.5f), Vector3.forward, 9f);
                bool hitGround = ps.Raycast(new Vector3(0, 20, -6), Vector3.down, out var gh, 40f);

                sb.Append("{\n");
                sb.Append($"  \"asset_id\": \"ENV-TEMPLE-001\",\n  \"unity\": \"{Application.unityVersion}\",\n");
                sb.Append($"  \"prefab\": \"{PrefabPath}\",\n  \"model\": \"{ModelPath}\",\n");
                sb.Append($"  \"bounds_size_m\": [{b.size.x:F3}, {b.size.y:F3}, {b.size.z:F3}],\n");
                sb.Append($"  \"bounds_min_y\": {b.min.y:F3},\n  \"bounds_center_xz\": [{b.center.x:F3}, {b.center.z:F3}],\n");
                sb.Append($"  \"root_rotation\": \"{go.transform.GetChild(0).localEulerAngles}\",\n  \"root_scale\": \"{go.transform.GetChild(0).localScale}\",\n");
                sb.Append($"  \"triangles\": {tris},\n  \"vertices\": {mesh.vertexCount},\n  \"submeshes\": {subs},\n");
                sb.Append($"  \"has_uv2_lightmap\": {(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1) ? "true" : "false")},\n");
                sb.Append($"  \"materials\": [\"{string.Join("\", \"", mats)}\"],\n");
                sb.Append($"  \"basecolor_srgb\": {(bImp != null && bImp.sRGBTexture ? "true" : "false")},\n");
                sb.Append($"  \"normal_is_normalmap\": {(nImp != null && nImp.textureType == TextureImporterType.NormalMap ? "true" : "false")},\n");
                sb.Append($"  \"mask_linear\": {(mImp != null && !mImp.sRGBTexture ? "true" : "false")},\n");
                sb.Append($"  \"keywords\": \"{(mat ? string.Join(" ", mat.shaderKeywords) : "")}\",\n");
                sb.Append($"  \"walkthrough_capsule_r{PlayerRadius}_h{PlayerHeight}\": {{ \"passage_z_clear\": {(passZ ? "true" : "false")}, \"passage_x_clear\": {(passX ? "true" : "false")}, \"control_wall_blocks\": {(control ? "true" : "false")} }},\n");
                sb.Append($"  \"collider_raycast_hit\": {(hitGround ? "true" : "false")}, \"collider_hit_y\": {(hitGround ? gh.point.y : -1f):F3},\n");

                // Captures: ortho front/side at the contact-sheet framing (17.98 px/m), a 3/4 view, and the gameplay camera.
                var cam = pru.camera;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.30f, 0.30f, 0.31f);
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 300f;
                pru.lights[0].intensity = 1.2f; pru.lights[0].transform.rotation = Quaternion.Euler(40f, 30f, 0f);
                pru.lights[1].intensity = 0.4f;
                pru.ambientColor = new Color(0.35f, 0.36f, 0.38f);
                var shots = new List<string>();
                void Shot(string name, Vector3 pos, Vector3 at, bool ortho, float sizeOrFov, int w, int h)
                {
                    cam.orthographic = ortho;
                    if (ortho) cam.orthographicSize = sizeOrFov; else cam.fieldOfView = sizeOrFov;
                    cam.transform.position = pos; cam.transform.LookAt(at);
                    var rect = new Rect(0, 0, w, h);
                    pru.BeginStaticPreview(rect); pru.Render(true); var tex = pru.EndStaticPreview();   // warm-up
                    Object.DestroyImmediate(tex);
                    pru.BeginStaticPreview(rect); pru.Render(true); tex = pru.EndStaticPreview();
                    var path = $"{OutDir}/unity_{name}.png";
                    File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                    shots.Add(path);
                }
                float zc = 10.78f * 0.5f, half = 22.247f * 0.5f;
                Shot("front", new Vector3(0, zc, -60), new Vector3(0, zc, 0), true, half, 800, 800);
                Shot("right", new Vector3(60, zc, 0), new Vector3(0, zc, 0), true, half, 800, 800);
                var q = new Vector3(0.7f, 0.62f, -0.7f).normalized;
                Shot("threequarter", new Vector3(0, 4.5f, 0) + q * 60f, new Vector3(0, 4.5f, 0), true, 12.25f, 800, 800);
                Shot("gameplay_25m", new Vector3(3f, 1.7f, -8.23f - 25f), new Vector3(0, 5f, 0), false, 60f, 1280, 720);
                Shot("passage_eye", new Vector3(0.3f, PassageFloor + 1.7f, -6f), new Vector3(0, PassageFloor + 0.8f, 0), false, 60f, 1280, 720);
                sb.Append($"  \"captures\": [\"{string.Join("\", \"", shots)}\"]\n}}\n");
                File.WriteAllText(ReportPath, sb.ToString());
                Debug.Log("TEMPLE_RESULT " + sb.ToString().Replace("\n", " "));
            }
            catch (System.Exception e)
            {
                Debug.LogError("TEMPLE_RESULT verify failed: " + e);
                File.WriteAllText(ReportPath, "{ \"error\": \"" + e.Message.Replace("\"", "'") + "\" }\n");
            }
            finally { pru.Cleanup(); }
        }
    }
}
