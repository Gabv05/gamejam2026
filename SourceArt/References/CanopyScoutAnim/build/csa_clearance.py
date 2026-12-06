# JAM-019: arm/hand vertices vs torso/head/leg vertices (KD-tree), per frame: min distance and count within 1 cm
import bpy, sys, json
import numpy as np
from mathutils import kdtree
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_author.py").read().split("if __name__ ==")[0]
exec(src)
ARMV = np.array([any(k in d for k in ("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow")) for d in DOM])
TORSO = np.array([any(k in d for k in ("Hip", "Pelvis", "Waist", "Spine", "Neck", "Head", "Thigh", "Calf", "Knee", "Ribs", "Breast")) for d in DOM]) & ~HAT
out = {}
for nm in ("Roll", "Idle", "Walk", "WalkSlow", "Run"):
    act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act; n = act["jam019_frames"]
    rows = []
    for f in range(0, n + 1, 1 if nm != "Idle" else 5):
        bpy.context.scene.frame_set(f); P = eval_mesh_world()
        T = P[TORSO]; kd = kdtree.KDTree(len(T))
        for i, p in enumerate(T): kd.insert(p, i)
        kd.balance()
        dg = bpy.context.evaluated_depsgraph_get(); me = mesh.evaluated_get(dg).data
        N = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("normal", N); N = N.reshape(-1, 3)[TORSO]
        depth = []
        for p in P[ARMV][::2]:
            co, i, d = kd.find(p)
            depth.append(-float(np.dot(p - np.array(co), N[i])) if d < 0.04 else -1.0)
        depth = np.array(depth)
        rows.append((f, round(float(depth.max()), 4), int((depth > 0.005).sum())))
    out[nm] = {"max_depth_m": max(r[1] for r in rows), "frames_with_>5mm_inside(f,maxdepth,count)": [r for r in rows if r[2] > 0]}
print("RESULT " + json.dumps(out))
