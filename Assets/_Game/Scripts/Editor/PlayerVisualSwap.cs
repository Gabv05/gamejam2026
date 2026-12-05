using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-018: swaps the model under Player/Visual (Player.prefab) between the Adventurer, the Canopy Scout (V1) and Canopy Scout V2,
    /// copying the Animator, PlayerAnimatorDriver, PlayerFootIK and PlayerHandIK components (and their serialized settings) onto the new model root.
    /// The model assets and Adventurer.controller are never modified, so any of them can be restored with the matching menu item.
    /// Per-model values (model offset, PlayerFootIK.soleOffset) come from <see cref="Preset"/>.
    /// </summary>
    public static class PlayerVisualSwap
    {
        const string PlayerPrefab = "Assets/_Game/Prefabs/Player.prefab";

        public sealed class Preset
        {
            public string name, modelPath, materialPath, controllerPath;
            public string retargetAvatarPath; // optional: avatar built by BuildRetargetAvatar (the model FBX is never edited)
            public float modelYOffset;   // raises the model so the animated soles rest on the floor
            public float soleOffset;     // PlayerFootIK.soleOffset: animated ankle height above the sole
        }

        public static readonly Preset Adventurer = new Preset
        {
            name = "Adventurer", modelPath = "Assets/_Game/Art/Models/Adventurer.fbx", materialPath = "Assets/_Game/Art/Materials/Adventurer.mat",
            controllerPath = "Assets/_Game/Art/Animations/Adventurer.controller", modelYOffset = 0f, soleOffset = 0.105f
        };
        public static readonly Preset ScoutV1 = new Preset
        {
            retargetAvatarPath = "Assets/_Game/Art/Animations/Avatars/CanopyScoutRetarget.asset",
            name = "CanopyScout", modelPath = "Assets/_Game/Art/Models/CanopyScout/CanopyScout.fbx", materialPath = "Assets/_Game/Art/Materials/CanopyScout.mat",
            controllerPath = "Assets/_Game/Art/Animations/CanopyScout.controller", modelYOffset = 0f, soleOffset = 0.105f
        };
        public static readonly Preset ScoutV2 = new Preset
        {
            retargetAvatarPath = "Assets/_Game/Art/Animations/Avatars/CanopyScoutV2Retarget.asset",
            name = "CanopyScoutV2", modelPath = "Assets/_Game/Art/Models/CanopyScoutV2/CanopyScoutV2.fbx", materialPath = "Assets/_Game/Art/Materials/CanopyScoutV2.mat",
            controllerPath = "Assets/_Game/Art/Animations/CanopyScout.controller", modelYOffset = 0.012f, soleOffset = 0.05f
        };

        [MenuItem("GameJam/Player/Visual -> Adventurer (fallback)")] static void MenuAdventurer() => Debug.Log(Swap(Adventurer));
        [MenuItem("GameJam/Player/Visual -> Canopy Scout V1")] static void MenuV1() => Debug.Log(Swap(ScoutV1));
        [MenuItem("GameJam/Player/Visual -> Canopy Scout V2")] static void MenuV2() => Debug.Log(Swap(ScoutV2));

        public static string Swap(Preset p) => Swap(p, null);

        /// <summary>controllerOverride: asset path of a controller to use instead of the preset's.</summary>
        public static string Swap(Preset p, string controllerOverride)
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(p.modelPath);
            if (fbx == null) return "ABORT: missing " + p.modelPath;
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                var visual = root.transform.Find("Visual");
                if (visual == null) return "ABORT: Player/Visual not found";

                // Remember the old components' serialized state.
                var oldAnim = visual.GetComponentInChildren<Animator>(true);
                Component oldDriver = null, oldFoot = null, oldHand = null, oldRopeHand = null;
                if (oldAnim != null)
                {
                    oldDriver = oldAnim.GetComponent<PlayerAnimatorDriver>();
                    oldFoot = oldAnim.GetComponent<PlayerFootIK>();
                    oldHand = oldAnim.GetComponent<PlayerHandIK>();
                    oldRopeHand = oldAnim.GetComponent<PlayerRopeHandIK>();
                }

                // Build the new model first, copy settings from the old components, then remove the old model.
                var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visual);
                model.transform.SetLocalPositionAndRotation(new Vector3(0f, p.modelYOffset, 0f), Quaternion.identity);
                model.transform.localScale = Vector3.one;
                var anim = model.GetComponent<Animator>();
                if (anim == null) anim = model.AddComponent<Animator>();
                anim.avatar = (p.retargetAvatarPath != null ? AssetDatabase.LoadAssetAtPath<Avatar>(p.retargetAvatarPath) : null) ?? FindAvatar(p.modelPath);
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerOverride ?? p.controllerPath);
                var skin = AssetDatabase.LoadAssetAtPath<Material>(p.materialPath);
                if (skin != null)
                    foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = skin; r.sharedMaterials = mats;
                    }

                CopyOrAdd<PlayerAnimatorDriver>(oldDriver, model);
                CopyOrAdd<PlayerFootIK>(oldFoot, model);
                CopyOrAdd<PlayerHandIK>(oldHand, model);
                CopyOrAdd<PlayerRopeHandIK>(oldRopeHand, model); // after PlayerHandIK: its goals are written last
                var so = new SerializedObject(model.GetComponent<PlayerAnimatorDriver>());
                so.FindProperty("animator").objectReferenceValue = anim;
                so.ApplyModifiedPropertiesWithoutUndo();
                var fso = new SerializedObject(model.GetComponent<PlayerFootIK>());
                fso.FindProperty("soleOffset").floatValue = p.soleOffset;
                fso.ApplyModifiedPropertiesWithoutUndo();

                for (int i = visual.childCount - 1; i >= 0; i--)
                {
                    var c = visual.GetChild(i).gameObject;
                    if (c != model) Object.DestroyImmediate(c);
                }
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
                return $"Player.prefab Visual -> {p.name} (controller {AssetDatabase.GetAssetPath(anim.runtimeAnimatorController)}, soleOffset {p.soleOffset}, yOffset {p.modelYOffset})";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>
        /// The clips were authored on the Adventurer's humanoid, whose muscle limits are wide (upper leg +-120 deg). Humanoid retargeting moves muscle values,
        /// so a model with Unity's default limits gets only about 60 percent of the leg swing (short strides, sliding feet). This builds a new avatar asset for the
        /// model's own skeleton and bone mapping with the Adventurer's limits copied bone by bone. The model FBX and its import settings are untouched.
        /// </summary>
        public static string BuildRetargetAvatar(Preset p)
        {
            var adv = ((ModelImporter)AssetImporter.GetAtPath(Adventurer.modelPath)).humanDescription;
            var mi = (ModelImporter)AssetImporter.GetAtPath(p.modelPath);
            var hd = mi.humanDescription;
            var human = hd.human;
            int copied = 0;
            for (int i = 0; i < human.Length; i++)
                foreach (var a in adv.human)
                    if (a.humanName == human[i].humanName) { human[i].limit = a.limit; copied++; break; }
            hd.human = human;
            hd.upperLegTwist = adv.upperLegTwist; hd.lowerLegTwist = adv.lowerLegTwist; hd.upperArmTwist = adv.upperArmTwist; hd.lowerArmTwist = adv.lowerArmTwist;
            hd.armStretch = adv.armStretch; hd.legStretch = adv.legStretch; hd.feetSpacing = adv.feetSpacing;
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(p.modelPath);
            var inst = Object.Instantiate(fbx);
            try
            {
                var avatar = AvatarBuilder.BuildHumanAvatar(inst, hd);
                if (avatar == null || !avatar.isValid || !avatar.isHuman) return "ABORT: built avatar invalid for " + p.name;
                avatar.name = System.IO.Path.GetFileNameWithoutExtension(p.retargetAvatarPath);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p.retargetAvatarPath));
                var existing = AssetDatabase.LoadAssetAtPath<Avatar>(p.retargetAvatarPath);
                if (existing != null) { EditorUtility.CopySerialized(avatar, existing); AssetDatabase.SaveAssets(); }
                else AssetDatabase.CreateAsset(avatar, p.retargetAvatarPath);
                AssetDatabase.SaveAssets();
                return $"Built {p.retargetAvatarPath}: limits copied for {copied} bones, valid={avatar.isValid} human={avatar.isHuman}";
            }
            finally { Object.DestroyImmediate(inst); }
        }

        /// <summary>Sets serialized float/vector fields on a Player.prefab component, e.g. SetField("PlayerLedgeClimb", "hangOffsetFromWall", "0.3"). Vector3 as "x,y,z".</summary>
        public static string SetField(string component, string field, string value)
        {
            if (EditorApplication.isPlaying) return "ABORT: exit Play mode first.";
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                Component target = null;
                foreach (var c in root.GetComponentsInChildren<Component>(true)) if (c != null && c.GetType().Name == component) { target = c; break; }
                if (target == null) return "ABORT: no component " + component;
                var so = new SerializedObject(target);
                var prop = so.FindProperty(field);
                if (prop == null) return "ABORT: no field " + field;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string before;
                if (prop.propertyType == SerializedPropertyType.Float) { before = prop.floatValue.ToString("R", inv); prop.floatValue = float.Parse(value, inv); }
                else if (prop.propertyType == SerializedPropertyType.Vector3)
                {
                    before = prop.vector3Value.ToString("F4"); var v = value.Split(',');
                    prop.vector3Value = new Vector3(float.Parse(v[0], inv), float.Parse(v[1], inv), float.Parse(v[2], inv));
                }
                else if (prop.propertyType == SerializedPropertyType.Boolean) { before = prop.boolValue.ToString(); prop.boolValue = bool.Parse(value); }
                else return "ABORT: unsupported type " + prop.propertyType;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
                return $"{component}.{field}: {before} -> {value}";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Avatar FindAvatar(string path)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Avatar a) return a;
            return null;
        }

        static void CopyOrAdd<T>(Component source, GameObject target) where T : Component
        {
            var dst = target.GetComponent<T>();
            if (dst == null) dst = target.AddComponent<T>();
            if (source != null && ComponentUtility_Copy(source)) UnityEditorInternal.ComponentUtility.PasteComponentValues(dst);
        }

        static bool ComponentUtility_Copy(Component c) => UnityEditorInternal.ComponentUtility.CopyComponent(c);
    }
}
