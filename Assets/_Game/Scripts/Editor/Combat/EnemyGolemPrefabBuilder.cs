using System.Linq;
using System.Text;
using GameJam.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-085: builds the rock golem enemy: its own Animator controller (Gab's is untouched), EnemyConfig_RockGolem.asset, Enemy_RockGolem.prefab, Decoy_RockGolem.prefab and
    /// Encounter_RockGolems.prefab. The golem is a WRAPPER around Gab's PF_RockGolem (his clips animate the model's root rotation, so the 180 degree turn that makes +Z forward
    /// lives on a Visual parent, not on the model). Existing config values are kept (only new assets get the starting values), so tuning survives a rebuild.
    /// </summary>
    public static class EnemyGolemPrefabBuilder
    {
        const string Dir = "Assets/_Game/Prefabs/Enemies";
        const string FbxPath = "Assets/_Game/Art/Models/RockGolem/SM_RockGolem.fbx";
        const string ControllerPath = "Assets/_Game/Art/Animations/RockGolem/AC_RockGolem_Enemy.controller";
        const float GolemScale = 0.3f; // 10.72 m standing model -> 3.2 m, 1.32x the 2.43 m player

        [MenuItem("GameJam/Enemies/Rebuild Rock Golem Prefabs")]
        public static void Rebuild()
        {
            var sb = new StringBuilder();
            AnimatorController controller = EnsureController(sb);
            EnemyConfig cfg = EnsureConfig(sb);
            Material barMat = EnemyPrefabBuilder.EnsureBarMaterial();
            AssetDatabase.SaveAssets();

            var ps = EditorSceneManager.NewPreviewScene();
            try
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Characters/PF_RockGolem.prefab");

                GameObject golem = NewRoot("Enemy_RockGolem", ps, src, controller, out Animator animator, out Transform visual);
                AddBoulderBoxes(golem);
                var cc = golem.AddComponent<CharacterController>();
                cc.center = new Vector3(0f, 5.2f, 0f); cc.radius = 2.7f; cc.height = 10.4f; cc.skinWidth = 0.2f; cc.slopeLimit = 50f; cc.stepOffset = 1.2f; cc.minMoveDistance = 0f;
                var health = golem.AddComponent<EnemyHealth>();
                var melee = golem.AddComponent<EnemyMelee>();
                var bar = golem.AddComponent<EnemyHealthBar>();
                Set(health, "config", cfg);
                var mso = new SerializedObject(melee);
                mso.FindProperty("config").objectReferenceValue = cfg;
                mso.FindProperty("animator").objectReferenceValue = animator;
                mso.FindProperty("visual").objectReferenceValue = visual;
                mso.FindProperty("startDormant").boolValue = true;
                mso.ApplyModifiedPropertiesWithoutUndo();
                Set(bar, "material", barMat);
                var golemAsset = Save(golem, Dir + "/Enemy_RockGolem.prefab", sb);

                GameObject decoy = NewRoot("Decoy_RockGolem", ps, src, controller, out _, out _);
                AddBoulderBoxes(decoy);
                var decoyAsset = Save(decoy, Dir + "/Decoy_RockGolem.prefab", sb);

                var root = new GameObject("Encounter_RockGolems");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, ps);
                var spotsRoot = new GameObject("Spots"); spotsRoot.transform.SetParent(root.transform, false);
                Vector3[] pos = { new Vector3(-8f, 0f, 2f), new Vector3(-4f, 0f, 7f), new Vector3(2f, 0f, 9f), new Vector3(8f, 0f, 5f), new Vector3(7f, 0f, -3f), new Vector3(-3f, 0f, -4f) };
                float[] yaw = { 20f, 150f, 80f, 230f, 300f, 40f };
                var spots = new Transform[pos.Length];
                for (int i = 0; i < pos.Length; i++)
                {
                    var sp = new GameObject("Spot_" + (i + 1)).transform;
                    sp.SetParent(spotsRoot.transform, false); sp.localPosition = pos[i]; sp.localRotation = Quaternion.Euler(0f, yaw[i], 0f);
                    spots[i] = sp;
                }
                var amb = root.AddComponent<GolemAmbush>();
                var aso = new SerializedObject(amb);
                aso.FindProperty("golemPrefab").objectReferenceValue = golemAsset;
                aso.FindProperty("decoyPrefab").objectReferenceValue = decoyAsset;
                aso.FindProperty("golemCount").intValue = 3;
                var sp2 = aso.FindProperty("spots"); sp2.arraySize = spots.Length;
                for (int i = 0; i < spots.Length; i++) sp2.GetArrayElementAtIndex(i).objectReferenceValue = spots[i];
                aso.ApplyModifiedPropertiesWithoutUndo();
                Save(root, Dir + "/Encounter_RockGolems.prefab", sb);
            }
            finally { EditorSceneManager.ClosePreviewScene(ps); }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("[EnemyGolemPrefabBuilder]\n" + sb);
        }

        /// <summary>
        /// Solid rock for the curled pose: three boxes on the root. Measured from the vertices of the Startup clip at frame 0 (root scale 0.3, model turned 180 degrees), world metres:
        /// the model spans x -1.33..1.32, y -0.02..1.19, z -1.80..1.46 (renderer bounds are looser: 2.98 x 1.72 x 3.66). Low slab y 0..0.75 covers x +-1.3, z -1.8..1.45; the upper
        /// hump y 0.75..1.0 covers x +-1.05, z -1.77..0.67; the peak y 1.0..1.2 covers x -0.5..0.9, z -1.44..0.33. Stored in local units (divided by the root scale).
        /// </summary>
        static void AddBoulderBoxes(GameObject root)
        {
            var low = root.AddComponent<BoxCollider>();
            low.center = new Vector3(0f, 0.375f, -0.17f) / GolemScale; low.size = new Vector3(2.62f, 0.75f, 3.24f) / GolemScale;
            var high = root.AddComponent<BoxCollider>();
            high.center = new Vector3(0f, 0.875f, -0.55f) / GolemScale; high.size = new Vector3(2.1f, 0.25f, 2.44f) / GolemScale;
            var peak = root.AddComponent<BoxCollider>();
            peak.center = new Vector3(0.2f, 1.1f, -0.555f) / GolemScale; peak.size = new Vector3(1.4f, 0.2f, 1.77f) / GolemScale;
        }

        static GameObject NewRoot(string name, UnityEngine.SceneManagement.Scene scene, GameObject src, AnimatorController controller, out Animator animator, out Transform visual)
        {
            var root = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.localScale = Vector3.one * GolemScale;
            visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localRotation = Quaternion.Euler(0f, 180f, 0f); // the FBX faces -Z
            var model = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
            model.transform.SetParent(visual, false);
            Object.DestroyImmediate(model.GetComponent<CapsuleCollider>()); // Gab's 10 m capsule; the controller / decoy capsule replaces it
            animator = model.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = controller;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            var ts = root.AddComponent<TraversalSurface>();
            var tso = new SerializedObject(ts); tso.FindProperty("refuse").intValue = (int)TraversalMoves.All; tso.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        static GameObject Save(GameObject root, string path, StringBuilder sb)
        {
            var asset = PrefabUtility.SaveAsPrefabAsset(root, path);
            sb.AppendLine("saved " + path + " " + (asset != null));
            Object.DestroyImmediate(root);
            return asset;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Own controller (Gab's AC_RockGolem and JAM-082's bridge copy stay as they are). Default state Dormant = Startup frozen on frame 0 (a curled boulder).
        /// Awaken: Dormant to Startup (forming, 4.3 s) to Idle. Idle/Walk by Walking, Attack trigger from either (Attack 2.333 s, impact 1.13 s). Curl = Startup at speed -2,
        /// entered by script (animator.Play) when it re-curls. There are no hit or death clips in the FBX; those are procedural.
        /// </summary>
        static AnimatorController EnsureController(StringBuilder sb)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (existing != null) return existing;
            var clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name, c => c);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Walking", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Awaken", AnimatorControllerParameterType.Trigger);
            AnimatorStateMachine sm = ac.layers[0].stateMachine;
            AnimatorState dormant = sm.AddState("Dormant"); dormant.motion = clips["Startup"]; dormant.speed = 0f;
            AnimatorState startup = sm.AddState("Startup"); startup.motion = clips["Startup"];
            AnimatorState idle = sm.AddState("Idle"); idle.motion = clips["Idle"];
            AnimatorState walk = sm.AddState("Walk"); walk.motion = clips["Walk"];
            AnimatorState attack = sm.AddState("Attack"); attack.motion = clips["Attack"];
            AnimatorState curl = sm.AddState("Curl"); curl.motion = clips["Startup"]; curl.speed = -2f;
            sm.defaultState = dormant;
            Trans(dormant, startup, false, 0f, 0f, ("Awaken", AnimatorConditionMode.If));
            Trans(startup, idle, true, 1f, 0.15f);
            Trans(idle, walk, false, 0f, 0.25f, ("Walking", AnimatorConditionMode.If));
            Trans(walk, idle, false, 0f, 0.25f, ("Walking", AnimatorConditionMode.IfNot));
            Trans(idle, attack, false, 0f, 0.12f, ("Attack", AnimatorConditionMode.If));
            Trans(walk, attack, false, 0f, 0.12f, ("Attack", AnimatorConditionMode.If));
            Trans(attack, idle, true, 0.95f, 0.15f);
            EditorUtility.SetDirty(ac);
            sb.AppendLine("created " + ControllerPath);
            return ac;
        }

        static void Trans(AnimatorState from, AnimatorState to, bool exit, float exitTime, float duration, params (string, AnimatorConditionMode)[] conds)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = exit; t.exitTime = exitTime; t.duration = duration; t.hasFixedDuration = true;
            foreach (var (p, m) in conds) t.AddCondition(m, 0f, p);
        }

        static EnemyConfig EnsureConfig(StringBuilder sb)
        {
            const string path = Dir + "/EnemyConfig_RockGolem.asset";
            var c = AssetDatabase.LoadAssetAtPath<EnemyConfig>(path);
            if (c != null) return c;
            c = ScriptableObject.CreateInstance<EnemyConfig>();
            c.disguised = true; c.wakeRadius = 8f; c.formSeconds = 4.3f; c.curlSeconds = 2.15f; c.dormantRadius = 0f; c.dormantHeight = 0f;
            c.maxHealth = 170f; c.hitInvulnerableSeconds = 0.12f;
            c.noticeRadius = 14f; c.alertSeconds = 0f;
            c.chaseSpeed = 3.4f; c.returnSpeed = 3.0f; c.acceleration = 8f; c.turnSpeed = 180f; c.attackTurnSpeed = 60f;
            c.slopeLimit = 50f; c.stepOffset = 1.2f; c.probeDistance = 3f; c.separationRadius = 3f;
            c.leashRadius = 30f; c.loseRadius = 26f; c.loseSeconds = 3f;
            c.damage = 20f; c.attackKnockback = true; c.attackStartRange = 2.8f; c.attackReach = 3.3f; c.attackHalfAngle = 70f;
            c.attackImpactTime = 1.13f; c.attackDuration = 2.2f; c.lockFacingBeforeImpact = 0.4f; c.recoverSeconds = 0.9f; c.attackCooldown = 2.6f; c.attackArmorAfter = 0.7f;
            c.hitStaggerSeconds = 0.4f; c.hitKnockSpeed = 1.2f; c.hitLeanDegrees = 5f;
            c.deathTipDegrees = -90f; c.deathFallSeconds = 1.2f; c.deathLift = 2.17f; c.deathLingerSeconds = 4f; c.deathSinkSeconds = 3f; c.deathSinkDepth = 3.2f;
            c.barWidth = 2.2f; c.barHeight = 0.3f; c.barOffsetY = 3.7f;
            AssetDatabase.CreateAsset(c, path);
            sb.AppendLine("created " + path);
            return c;
        }
    }
}
