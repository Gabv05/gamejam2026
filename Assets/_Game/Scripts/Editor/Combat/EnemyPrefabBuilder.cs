using System.Text;
using GameJam.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameJam.Editor
{
    /// <summary>JAM-081: rebuilds Enemy_Monkey.prefab (variant of Gab's PF_MonkeyEnemy) and Encounter_Monkeys.prefab. Keeps an existing EnemyConfig_Monkey.asset (only sets deathLift).</summary>
    public static class EnemyPrefabBuilder
    {
        const string Dir = "Assets/_Game/Prefabs/Enemies";

        [MenuItem("GameJam/Enemies/Rebuild All Enemy Prefabs")]
        public static void RebuildAll() { Rebuild(); EnemyGolemPrefabBuilder.Rebuild(); }

        /// <summary>The transparent URP Unlit material every EnemyHealthBar uses. Created once, kept afterwards.</summary>
        public static Material EnsureBarMaterial()
        {
            const string path = Dir + "/Mat_EnemyHealthBar.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Mat_EnemyHealthBar" };
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            m.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        [MenuItem("GameJam/Enemies/Rebuild Monkey Prefabs")]
        public static void Rebuild()
        {
        var sb = new StringBuilder();
        var barMat = EnsureBarMaterial();
        const string dir="Assets/_Game/Prefabs/Enemies";
        string cfgPath=dir+"/EnemyConfig_Monkey.asset", monkeyPath=dir+"/Enemy_Monkey.prefab", encPath=dir+"/Encounter_Monkeys.prefab";
        var cfg=AssetDatabase.LoadAssetAtPath<EnemyConfig>(cfgPath);
        if(cfg==null){ cfg=ScriptableObject.CreateInstance<EnemyConfig>(); AssetDatabase.CreateAsset(cfg,cfgPath); }
        cfg.deathLift=0.51f; EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets();
        var ps=EditorSceneManager.NewPreviewScene();
        try {
         var src=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Characters/PF_MonkeyEnemy.prefab");
         var inst=(GameObject)PrefabUtility.InstantiatePrefab(src,ps); inst.name="Enemy_Monkey";
         inst.transform.localScale=Vector3.one*1.3f; inst.layer=0;
         var cap=inst.GetComponent<CapsuleCollider>(); var ccenter=cap.center; var cr=cap.radius; var ch=cap.height;
         Object.DestroyImmediate(cap);
         var model=inst.transform.Find("SM_MonkeyEnemy"); model.localRotation=Quaternion.Euler(0,180,0);
         var cc=inst.AddComponent<CharacterController>(); cc.center=ccenter; cc.radius=cr; cc.height=ch; cc.skinWidth=0.03f; cc.slopeLimit=50; cc.stepOffset=0.35f; cc.minMoveDistance=0f;
         var health=inst.AddComponent<EnemyHealth>(); var melee=inst.AddComponent<EnemyMelee>();
         var bar=inst.AddComponent<EnemyHealthBar>(); var bso=new SerializedObject(bar); bso.FindProperty("material").objectReferenceValue=barMat; bso.ApplyModifiedPropertiesWithoutUndo();
         var ts=inst.AddComponent<TraversalSurface>(); var tso=new SerializedObject(ts); tso.FindProperty("refuse").intValue=(int)TraversalMoves.All; tso.ApplyModifiedPropertiesWithoutUndo();
         var hso=new SerializedObject(health); hso.FindProperty("config").objectReferenceValue=cfg; hso.ApplyModifiedPropertiesWithoutUndo();
         var mso=new SerializedObject(melee); mso.FindProperty("config").objectReferenceValue=cfg; mso.FindProperty("animator").objectReferenceValue=model.GetComponent<Animator>(); mso.FindProperty("visual").objectReferenceValue=model; mso.ApplyModifiedPropertiesWithoutUndo();
         var saved=PrefabUtility.SaveAsPrefabAsset(inst,monkeyPath); sb.AppendLine("saved "+monkeyPath+" "+(saved!=null)+" variantOf "+AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(saved)));
         Object.DestroyImmediate(inst);
         // encounter
         var mk=AssetDatabase.LoadAssetAtPath<GameObject>(monkeyPath);
         var root=new GameObject("Encounter_Monkeys"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,ps);
         var posts=new GameObject("Posts"); posts.transform.SetParent(root.transform,false);
         var mons=new GameObject("Monkeys"); mons.transform.SetParent(root.transform,false);
         Vector3[] pp={new Vector3(-3.5f,0,4.5f),new Vector3(0,0,7f),new Vector3(3.5f,0,4.5f)};
         var postT=new Transform[3]; var melees=new EnemyMelee[3];
         for(int i=0;i<3;i++){ var p=new GameObject("Post_"+(i+1)); p.transform.SetParent(posts.transform,false); p.transform.localPosition=pp[i]; p.transform.localRotation=Quaternion.Euler(0,180,0); postT[i]=p.transform;
          var m=(GameObject)PrefabUtility.InstantiatePrefab(mk,ps); m.name="Monkey_"+(i+1); m.transform.SetParent(mons.transform,false); m.transform.localPosition=pp[i]; m.transform.localRotation=Quaternion.Euler(0,180,0);
          var me=m.GetComponent<EnemyMelee>(); var so=new SerializedObject(me); so.FindProperty("startDormant").boolValue=true; so.ApplyModifiedPropertiesWithoutUndo(); melees[i]=me; }
         var enc=root.AddComponent<EnemyEncounter>(); var eso=new SerializedObject(enc);
         var mp=eso.FindProperty("monkeys"); mp.arraySize=3; for(int i=0;i<3;i++) mp.GetArrayElementAtIndex(i).objectReferenceValue=melees[i];
         var pr=eso.FindProperty("posts"); pr.arraySize=3; for(int i=0;i<3;i++) pr.GetArrayElementAtIndex(i).objectReferenceValue=postT[i];
         eso.ApplyModifiedPropertiesWithoutUndo();
         var es=PrefabUtility.SaveAsPrefabAsset(root,encPath); sb.AppendLine("saved "+encPath+" "+(es!=null));
         Object.DestroyImmediate(root);
        } finally { EditorSceneManager.ClosePreviewScene(ps); }
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Debug.Log("[EnemyPrefabBuilder]\n" + sb);
        }
    }
}
