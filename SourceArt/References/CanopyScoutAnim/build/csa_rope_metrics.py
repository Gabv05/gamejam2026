# JAM-022 metrics: grip contract (rope points, midpoint drift, line deviation), finger/rope and finger/finger intersection,
# arm vs head/torso depth, arm vs hat brim, loop seams, backflip rotation/COM, blend-midpoint grip drift.
# Blender -b CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_rope_metrics.py [-- Clip ...]
import bpy, sys, json, math
import numpy as np
from mathutils import kdtree, Vector, Quaternion
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_rope.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
sc = bpy.context.scene
g0 = bpy.data.actions["CanopyScout_RopeHang"]["jam022_grip_blender"]; GEO["XR"], GEO["YR"], GEO["ZG"] = g0[0], g0[1], g0[2]
Gp = Vector(g0)
FING = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky")) for d in DOM]) for s in ("Left", "Right")}
HANDV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky")) for d in DOM]) for s in ("Left", "Right")}
ARMV = np.array([any(k in d for k in ("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow", "UpperarmTwist02")) for d in DOM])
TORSO = np.array([any(k in d for k in ("Hip", "Pelvis", "Waist", "Spine", "Neck", "Head", "Thigh", "Calf", "Knee", "Ribs", "Breast")) for d in DOM]) & ~HAT
HATONLY = HAT & ~BRAID
FR = 0.0085
WHO = []   # finger capsule radius
def posed_D(bn):
    pb = arm.pose.bones[bn]; return (pb.matrix.to_3x3() @ arm.data.bones[bn].matrix_local.to_3x3().inverted()).to_quaternion()
def rope_points():
    out = {}
    for side in ("Left", "Right"):
        pb = arm.pose.bones[S(side, "Hand")]; out[side] = pb.head + posed_D(S(side, "Hand")) @ GLOC[side]
    return out
def seg_pts(side, fn):
    pts = []
    for i in (1, 2, 3):
        pb = arm.pose.bones[S(side, "%s%d" % (fn, i))]; pts.append(pb.head.copy())
    pts.append(arm.pose.bones[S(side, "%s3" % fn)].tail.copy()); return pts
def segdist(p1, q1, p2, q2):
    p1, q1, p2, q2 = map(np.array, (p1, q1, p2, q2)); best = 9.0
    for t in np.linspace(0, 1, 9):
        a = p1 + (q1 - p1) * t; d2 = q2 - p2; u = np.clip(np.dot(a - p2, d2) / max(1e-9, np.dot(d2, d2)), 0, 1)
        best = min(best, float(np.linalg.norm(a - (p2 + d2 * u))))
    return best
def finger_overlap(side):
    F = {fn: seg_pts(side, fn) for fn in ("Index", "Mid", "Ring", "Pinky", "Thumb")}
    worst = 9.0; who = None
    pairs = [("Index", "Mid"), ("Mid", "Ring"), ("Ring", "Pinky")] + [("Thumb", f) for f in ("Index", "Mid", "Ring", "Pinky")]
    for a_, b_ in pairs:
        for i in range(3):
            for j in range(3):
                if a_ != "Thumb" and i != j: continue
                if a_ == "Thumb" and i == 0: continue
                d = segdist(F[a_][i], F[a_][i + 1], F[b_][j], F[b_][j + 1]) - 2 * FR
                if d < worst: worst, who = d, "%s%d/%s%d" % (a_, i + 1, b_, j + 1)
    return worst, who
def frame_metrics(gripping, P=None):
    r = {}
    rp = rope_points(); mid = (rp["Left"] + rp["Right"]) / 2
    if gripping:
        r["grip_mid"] = [round(v, 4) for v in mid]
        r["mid_drift_cm"] = round((mid - Gp).length * 100, 3)
        r["line_dev_cm"] = round(max(math.hypot(p.x - GEO["XR"], p.y - GEO["YR"]) for p in rp.values()) * 100, 3)
        r["top_above_cm"] = round((rp["Right"].z - rp["Left"].z) * 100, 2)
        P = eval_mesh_world() if P is None else P
        dep = 0.0
        for side in ("Left", "Right"):
            V = P[HANDV[side]]; d = np.hypot(V[:, 0] - GEO["XR"], V[:, 1] - GEO["YR"])
            zc = rp[side].z; m = np.abs(V[:, 2] - zc) < 0.08
            if m.any(): dep = max(dep, float((ROPE_R - d[m]).max()))
        r["rope_pen_mm"] = round(max(0.0, dep) * 1000, 2)
    fo = [finger_overlap(s) for s in ("Left", "Right")]
    w = min(fo, key=lambda x: x[0]); r["finger_overlap_mm"] = round(-min(0.0, w[0]) * 1000, 2); r["finger_overlap_pair"] = w[1]
    return r
def body_clear(P):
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
    k = int(np.argmax(depth)); pa = P[ARMV][::2][k]; co, i, d = kd.find(pa)
    WHO.append((DOM[ARMV][::2][k], DOM[TORSO][i], round(float(depth[k]) * 100, 2)))
    H = P[HATONLY]; kh = kdtree.KDTree(len(H))
    for i, p in enumerate(H): kh.insert(p, i)
    kh.balance()
    hd = min(kh.find(p)[2] for p in P[ARMV][::3])
    hcount = sum(1 for p in P[ARMV][::3] if kh.find(p)[2] < 0.006)
    return round(float(depth.max()) * 100, 2), int((depth > 0.005).sum()), round(hd * 100, 2), hcount
GRIPF = {"RopeHang": "all", "RopeSwingForward": "all", "RopeSwingBack": "all", "RopeGrab": "end", "RopeCatch": "end", "RopeRelease": "start", "RopeReachAir": "none"}
names = [a for a in ARGS if not a.startswith("-")] or list(GRIPF)
OUT = {"grip_blender": list(Gp), "grip_unity_from_root": [round(-Gp.x, 4), round(Gp.z, 4), round(-Gp.y, 4)]}
for nm in names:
    act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act; n = act["jam019_frames"]
    rows = []; Ps = []
    for f in range(n + 1):
        sc.frame_set(f); vl.update(); P = eval_mesh_world(); Ps.append(P)
        gm = GRIPF[nm]; grip = gm == "all" or (gm == "end" and f == n) or (gm == "start" and f == 0)
        r = {"f": f}; r.update(frame_metrics(grip, P))
        bd, bc, hd, hc = body_clear(P); r.update(body_depth_cm=bd, body_pts_over5mm=bc, hat_min_cm=hd, hat_pts_within6mm=hc)
        if nm == "RopeRelease":
            q = posed_D(HIP); fwd = q @ Vector((0, 0, 1)); r["hip_up_pitch_deg"] = round(math.degrees(math.atan2(-fwd.y, fwd.z)), 2)
            r["com"] = [round(v, 4) for v in com_from_pose()]
        r["who"] = WHO[-1]
        rows.append(r)
    g = [r for r in rows if "grip_mid" in r]
    S_ = {"frames": n, "len_s": round(n / FPS, 4), "loop": bool(act["jam019_loop"])}
    if g:
        S_.update(grip_frames=len(g), grip_mid_first=g[0]["grip_mid"], max_mid_drift_cm=max(r["mid_drift_cm"] for r in g), max_line_dev_cm=max(r["line_dev_cm"] for r in g),
                  min_top_above_cm=min(r["top_above_cm"] for r in g), max_rope_pen_mm=max(r["rope_pen_mm"] for r in g))
    S_.update(max_finger_overlap_mm=max(r["finger_overlap_mm"] for r in rows), worst_finger_pair=max(rows, key=lambda r: r["finger_overlap_mm"])["finger_overlap_pair"],
              max_body_depth_cm=max(r["body_depth_cm"] for r in rows), worst_body_frame=max(rows, key=lambda r: r["body_depth_cm"])["f"], worst_body_who=max(rows, key=lambda r: r["body_depth_cm"])["who"],
              min_hat_clear_cm=min(r["hat_min_cm"] for r in rows), hat_contact_frames=[r["f"] for r in rows if r["hat_pts_within6mm"] > 0])
    if act["jam019_loop"]:
        acc = lambda a, b, c: float(np.abs(a - 2 * b + c).max())
        S_.update(seam_pos_mm=round(float(np.abs(Ps[0] - Ps[n]).max()) * 1000, 3), seam_accel_mm=round(acc(Ps[1], Ps[0], Ps[n - 1]) * 1000, 3),
                  interior_accel_max_mm=round(max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, n)) * 1000, 3))
    if nm == "RopeRelease":
        p = [r["hip_up_pitch_deg"] for r in rows]; un = [p[0]]
        for v in p[1:]:
            d = v - un[-1]; d = (d + 180) % 360 - 180; un.append(un[-1] + d)
        vel = [abs(un[i + 1] - un[i]) * FPS for i in range(n)]
        c = [r["com"] for r in rows]
        S_.update(flip_pitch_unwrapped_deg=[round(v, 1) for v in un], flip_total_deg=round(un[-1] - un[0], 1), flip_peak_deg_s=round(max(vel), 1),
                  com_path_dev_cm=round(max(math.dist(c[f], [c[0][k] + (c[-1][k] - c[0][k]) * smooth(f / n) for k in range(3)]) for f in range(n + 1)) * 100, 2),
                  com_start=c[0], com_end=c[-1])
    S_["rows"] = rows
    OUT[nm] = S_
# blend midpoint test: per-bone local slerp 0.5 between Hang and each swing pose at the same normalized time (approximates a 1D blend tree)
def local_pose(act, f):
    arm.animation_data.action = act; sc.frame_set(f); vl.update()
    return {pb.name: (pb.rotation_quaternion.copy(), pb.location.copy()) for pb in arm.pose.bones}
bl = {}
for other in ("RopeSwingForward", "RopeSwingBack"):
    if other not in names and names != list(GRIPF): continue
    worst = 0.0; worstl = 0.0
    for fs in range(0, 31, 3):
        A = local_pose(bpy.data.actions["CanopyScout_RopeHang"], 2 * fs); Bp = local_pose(bpy.data.actions["CanopyScout_" + other], fs)
        arm.animation_data.action = None
        for bn, (q, l) in A.items():
            q2, l2 = Bp[bn]; pb = arm.pose.bones[bn]
            pb.rotation_quaternion = slerp(q, q2, 0.5); pb.location = l.lerp(l2, 0.5)
        vl.update()
        rp = rope_points(); mid = (rp["Left"] + rp["Right"]) / 2
        worst = max(worst, (mid - Gp).length); worstl = max(worstl, max(math.hypot(p.x - GEO["XR"], p.y - GEO["YR"]) for p in rp.values()))
    bl[other] = {"max_mid_drift_cm": round(worst * 100, 2), "max_line_dev_cm": round(worstl * 100, 2)}
OUT["blend_mid_0.5"] = bl
json.dump(OUT, open("/private/tmp/claude-501/s/306865719138/scratchpad/j22/metrics.json", "w"), indent=1, default=str)
print("RESULT " + json.dumps({k: ({kk: vv for kk, vv in v.items() if kk != "rows"} if isinstance(v, dict) else v) for k, v in OUT.items()}, default=str))
