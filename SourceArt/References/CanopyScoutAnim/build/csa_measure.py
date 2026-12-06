import bpy, json, numpy as np
from mathutils import Vector
ob = bpy.data.objects["CSA_ScoutMesh"]; arm = bpy.data.objects["Female"]; me = ob.data
co = np.zeros(len(me.vertices)*3); me.vertices.foreach_get("co", co); co = co.reshape(-1,3)
gi = {g.index: g.name for g in ob.vertex_groups}
dom = []
for v in me.vertices:
    g = max(v.groups, key=lambda g: g.weight, default=None); dom.append(gi[g.group] if g else "")
dom = np.array(dom)
R = {"mesh_min_z": float(co[:,2].min()), "mesh_max_z": float(co[:,2].max()), "bbox_min": co.min(0).tolist(), "bbox_max": co.max(0).tolist()}
for s in ("L","R"):
    m = np.array([("_%s_" % s in d) and any(k in d for k in ("Foot","Toe")) for d in dom])
    c = co[m]; foot = arm.data.bones["CC_Base_%s_Foot" % s].head_local; toe = arm.data.bones["CC_Base_%s_ToeBase" % s].head_local
    low = c[c[:,2] < c[:,2].min() + 0.012]
    R[s] = {"n": int(m.sum()), "min_z": float(c[:,2].min()), "heel_y": float(c[:,1].max()), "toe_y": float(c[:,1].min()), "x_rng": [float(c[:,0].min()), float(c[:,0].max())],
            "sole_y_rng": [float(low[:,1].min()), float(low[:,1].max())], "ankle": list(foot), "toebase": list(toe)}
# per-region radius for torso (for ground checks), body widths
for bn in ("CC_Base_Hip","CC_Base_Spine02","CC_Base_Head","CC_Base_L_Upperarm","CC_Base_L_Thigh"):
    R["head_"+bn] = list(arm.data.bones[bn].head_local)
print("RESULT", json.dumps(R))
