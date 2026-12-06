// JAM-054: re-projects tree instances from an older TerrainData onto the current heights (slope, path, temple, spawn, route and collider filters). Owner: level designer; editor-only.
using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using UnityEditor; using UnityEngine; using UnityEngine.SceneManagement;
namespace GameJam.Editor.World {
public static class TreeRestorer {
  public static string OldAssetPath="Temp/old_terraindata.asset";
  const string Tmp="Assets/_Game/Levels/Jungle/Tmp_OldTD.asset";
  public static string Run(bool apply){
    var sb=new StringBuilder(); var terr=Terrain.activeTerrain; var td=terr.terrainData; var o=terr.transform.position; var size=td.size;
    File.Copy(OldAssetPath,Tmp,true); AssetDatabase.ImportAsset(Tmp,ImportAssetOptions.ForceSynchronousImport);
    var old=AssetDatabase.LoadAssetAtPath<TerrainData>(Tmp); if(old==null){return "old TD failed";}
    var oldInst=old.treeInstances; sb.AppendLine("old instances="+oldInst.Length+" oldSize="+old.size);
    // map prototypes by prefab
    var np=td.treePrototypes; var op=old.treePrototypes; var map=new int[op.Length];
    for(int i=0;i<op.Length;i++){ map[i]=-1; for(int j=0;j<np.Length;j++) if(np[j].prefab==op[i].prefab) {map[i]=j;break;} }
    sb.AppendLine("proto map: "+string.Join(",",map));
    float[] radius=new float[np.Length]; for(int j=0;j<np.Length;j++){ var cs=np[j].prefab.GetComponentsInChildren<CapsuleCollider>(true); radius[j]=cs.Length>0?Mathf.Max(0.5f,cs.Max(c=>c.radius)):0.3f; }
    var alpha=td.GetAlphamaps(0,0,td.alphamapWidth,td.alphamapHeight); int AW=td.alphamapWidth;
    var sc=ClimbRouteBuilder.ConceptScene(); var roots=sc.GetRootGameObjects();
    var temples=roots.Where(g=>g.name.StartsWith("SM_JungleTemple")).Select(g=>{var rs=g.GetComponentsInChildren<Renderer>(); Bounds b=rs[0].bounds; foreach(var r in rs)b.Encapsulate(r.bounds); return b;}).ToList();
    var spawn=roots.First(g=>g.name=="PlayerSpawn").transform.position;
    var keepOut=new List<Vector3>(); var cr=roots.FirstOrDefault(g=>g.name==ClimbRouteBuilder.RootName); if(cr!=null) foreach(Transform route in cr.transform){ if(route.name.StartsWith("Route_")&&route.childCount>0){ keepOut.Add(route.GetChild(0).position); keepOut.Add(route.GetChild(route.childCount-1).position);} else if(route.name.StartsWith("WallRun_")) foreach(Transform c in route) keepOut.Add(c.position); }
    Physics.SyncTransforms();
    var kept=new List<TreeInstance>(); var reasons=new Dictionary<string,int>(); void Drop(string r){ reasons[r]=reasons.ContainsKey(r)?reasons[r]+1:1; }
    var buf=new Collider[16]; var perProto=new int[np.Length];
    foreach(var t in oldInst){ int pi=map[t.prototypeIndex]; if(pi<0){Drop("proto missing");continue;}
      float nx=t.position.x,nz=t.position.z; float wx=o.x+nx*size.x,wz=o.z+nz*size.z; float h=td.GetInterpolatedHeight(nx,nz);
      float steep=td.GetSteepness(nx,nz); if(steep>30f){Drop("slope>30");continue;}
      int ax=Mathf.Clamp((int)(nx*(AW-1)+0.5f),0,AW-1), az=Mathf.Clamp((int)(nz*(AW-1)+0.5f),0,AW-1); if(alpha[az,ax,3]>0.4f){Drop("path layer (RockyTrail)");continue;}
      bool near=false; foreach(var b in temples){ var bb=b; bb.Expand(new Vector3(16f,1000f,16f)); if(bb.Contains(new Vector3(wx,b.center.y,wz))){near=true;break;} } if(near){Drop("near temple (8 m)");continue;}
      if(Vector2.Distance(new Vector2(wx,wz),new Vector2(spawn.x,spawn.z))<12f){Drop("near spawn/start (12 m)");continue;}
      bool nearRoute=false; foreach(var k in keepOut) if(Vector2.Distance(new Vector2(wx,wz),new Vector2(k.x,k.z))<9f){nearRoute=true;break;} if(nearRoute){Drop("near climb route ends (9 m)");continue;}
      var p=new Vector3(wx,o.y+h,wz); float r=radius[pi]; int n=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*(0.3f+r),p+Vector3.up*(4f),r,buf,~0,QueryTriggerInteraction.Ignore); bool blocked=false; for(int i=0;i<n;i++){ if(buf[i] is TerrainCollider) continue; if(buf[i].GetComponentInParent<CharacterController>()!=null) continue; blocked=true;break;} if(blocked){Drop("inside/under rock, cliff or slab collider");continue;}
      var ni=t; ni.prototypeIndex=pi; ni.position=new Vector3(nx,h/size.y,nz); kept.Add(ni); perProto[pi]++; }
    sb.AppendLine("kept="+kept.Count+" dropped="+(oldInst.Length-kept.Count)); foreach(var kv in reasons.OrderByDescending(k=>k.Value)) sb.AppendLine("  drop "+kv.Key+": "+kv.Value);
    sb.AppendLine("per prototype: "+string.Join(",",perProto));
    if(apply){ td.SetTreeInstances(kept.ToArray(),false); EditorUtility.SetDirty(td); AssetDatabase.SaveAssets(); sb.AppendLine("applied; treeInstanceCount="+td.treeInstanceCount); }
    AssetDatabase.DeleteAsset(Tmp); 
    return sb.ToString(); }
  public static string Dry()=>Run(false); public static string Apply()=>Run(true);
  // Restores tree instances from an older TerrainData: git show 2d80c81:Assets/_Game/Levels/Jungle/Jungle_Map_Main_TerrainData.asset > Temp/old_terraindata.asset (plain binary, not LFS)
}
}
