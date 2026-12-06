# JAM-019 Batches 2-4 metrics: arm vs body (incl. holsters) depth, floor penetration, stance-foot slide, loop seams,
# hand height vs head top, ledge/wall block penetration (Batch 3), box penetration and root path (Batch 4).
# Blender -b CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_batch_metrics.py -- Clip [Clip ...]
import bpy, sys, json, math
import numpy as np
from mathutils import kdtree, Vector
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_batches.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
sc = bpy.context.scene
ARMV = np.array([any(k in d for k in ("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow", "UpperarmTwist02")) for d in DOM])
TORSO = np.array([any(k in d for k in ("Hip", "Pelvis", "Waist", "Spine", "Neck", "Head", "Thigh", "Calf", "Knee", "Ribs", "Breast")) for d in DOM]) & ~HAT
FOOT = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
HANDONLY = np.array([any(k in d for k in ("Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky")) for d in DOM])
def body_clear(P):
    T = P[TORSO]; kd = kdtree.KDTree(len(T))
    for i, p in enumerate(T): kd.insert(p, i)
    kd.balance()
    dg = bpy.context.evaluated_depsgraph_get(); me = mesh.evaluated_get(dg).data
    N = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("normal", N); N = N.reshape(-1, 3)[TORSO]
    A = P[ARMV][::2]; names = DOM[ARMV][::2]; best = (-1.0, None)
    for j, p in enumerate(A):
        co, i, d = kd.find(p)
        if d < 0.04:
            dep = -float(np.dot(p - np.array(co), N[i]))
            if dep > best[0]: best = (dep, (names[j], DOM[TORSO][i]))
    return best
LEDGE = {"wall_y": -0.17, "top_z": 1.80}
def block_pen(P, top_z, mask):
    V = P[mask]; inside = (V[:, 1] < LEDGE["wall_y"]) & (V[:, 2] < top_z)
    if not inside.any(): return 0.0, None
    dep = np.minimum(LEDGE["wall_y"] - V[inside, 1], top_z - V[inside, 2]); k = int(np.argmax(dep))
    return float(dep[k]), DOM[mask][inside][k]
names = [a for a in ARGS if not a.startswith("-")]
OUT = {}
prepare()
for nm in names:
    act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act; n = act["jam019_frames"]
    Ps = []; rows = []
    for f in range(n + 1):
        sc.frame_set(f); vl.update(); P = eval_mesh_world(); Ps.append(P)
        bd, who = body_clear(P)
        r = {"f": f, "body_depth_cm": round(bd * 100, 2), "who": who, "min_z": round(float(P[BODY, 2].min()), 4),
             "hand_top_z": round(float(P[HANDONLY, 2].max()), 3), "head_top_z": round(float(P[HAT | (np.array(["Head" in d for d in DOM])), 2].max()), 3),
             "hip": [round(v, 4) for v in (arm.matrix_world @ arm.pose.bones[HIP].head)]}
        if nm.startswith("Ledge") or nm == "ClimbUp":
            tz = LEDGE["top_z"] + (CLIMB_COMP(f) if nm == "ClimbUp" else 0.0)
            bp, bw = block_pen(P, tz, ~HANDONLY); hp, hw = block_pen(P, tz, HANDONLY)
            r.update(block_pen_body_cm=round(bp * 100, 2), block_who=bw, block_pen_hands_cm=round(hp * 100, 2))
            HL = arm.pose.bones[S("Left", "Hand")].head; HR = arm.pose.bones[S("Right", "Hand")].head
            r["wrists"] = [[round(v, 3) for v in HL], [round(v, 3) for v in HR]]
        if nm == "Vault":
            V = P[~HAT]; ins = (V[:, 2] < BOX_TOP) & (V[:, 1] < BOX_NEAR) & (V[:, 1] > BOX_FAR) & (np.abs(V[:, 0]) < BOX_HALFW)
            r["box_pen_cm"] = round(float(np.minimum(BOX_TOP - V[ins, 2], np.minimum(BOX_NEAR - V[ins, 1], V[ins, 1] - BOX_FAR)).max()) * 100, 2) if ins.any() else 0.0
            r["com"] = [round(v, 4) for v in com_from_pose()]
        rows.append(r)
    # stance-foot slide: sole verts on the floor in consecutive frames (in-place clips: should not move)
    slides = []
    for side in ("Left", "Right"):
        m = FOOT[side]
        for f in range(n):
            a, b = Ps[f][m], Ps[f + 1][m]
            gz = 0.0
            c = (a[:, 2] < SOLE_Z + 0.012 + gz) & (b[:, 2] < SOLE_Z + 0.012 + gz)
            if c.sum() < 5: continue
            dv = (b[c] - a[c]) * FPS; slides.append(float(np.hypot(np.median(dv[:, 0]), np.median(dv[:, 1]))))
    S_ = {"frames": n, "len_s": round(n / FPS, 4), "loop": bool(act["jam019_loop"]),
          "max_body_depth_cm": max(r["body_depth_cm"] for r in rows), "worst_body": max(rows, key=lambda r: r["body_depth_cm"])["who"],
          "worst_body_f": max(rows, key=lambda r: r["body_depth_cm"])["f"],
          "min_body_z_m": min(r["min_z"] for r in rows), "max_hand_minus_headtop_m": round(max(r["hand_top_z"] - r["head_top_z"] for r in rows), 3),
          "stance_samples": len(slides), "slide_p50_m_s": round(float(np.median(slides)), 4) if slides else None, "slide_max_m_s": round(max(slides), 4) if slides else None,
          "hip_first": rows[0]["hip"], "hip_last": rows[-1]["hip"]}
    if act["jam019_loop"]:
        acc = lambda a, b, c: float(np.abs(a - 2 * b + c).max())
        S_.update(seam_pos_mm=round(float(np.abs(Ps[0] - Ps[n]).max()) * 1000, 3), seam_accel_mm=round(acc(Ps[1], Ps[0], Ps[n - 1]) * 1000, 3),
                  interior_accel_max_mm=round(max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, n)) * 1000, 3))
    if "block_pen_body_cm" in rows[0]:
        S_.update(max_wall_pen_body_cm=max(r["block_pen_body_cm"] for r in rows), wall_pen_who=max(rows, key=lambda r: r["block_pen_body_cm"])["block_who"],
                  wall_pen_f=max(rows, key=lambda r: r["block_pen_body_cm"])["f"], max_wall_pen_hands_cm=max(r["block_pen_hands_cm"] for r in rows),
                  wrists_f0=rows[0]["wrists"], wrists_last=rows[-1]["wrists"])
        if "Shimmy" in nm:
            S_["lh_x"] = [r["wrists"][0][0] for r in rows]; S_["rh_x"] = [r["wrists"][1][0] for r in rows]
    if nm == "Vault":
        S_.update(max_box_pen_cm=max(r["box_pen_cm"] for r in rows), box_pen_f=max(rows, key=lambda r: r["box_pen_cm"])["f"],
                  com_first=rows[0]["com"], com_last=rows[-1]["com"])
    if nm == "ClimbUp":
        S_["hip_path"] = [rows[f]["hip"] for f in range(0, n + 1, 6)]
    S_["rows"] = rows
    OUT[nm] = S_
json.dump(OUT, open("/private/tmp/claude-501/s/306865719138/scratchpad/j22/bmetrics_%s.json" % "_".join(names), "w"), indent=1, default=str)
print("RESULT " + json.dumps({k: {kk: vv for kk, vv in v.items() if kk != "rows"} for k, v in OUT.items()}, default=str))
