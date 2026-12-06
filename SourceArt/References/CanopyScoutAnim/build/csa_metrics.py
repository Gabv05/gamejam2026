# JAM-019 metrics: foot slide (contact sole verts vs ground speed), loop seam, roll root/COM path, floor contact sequence.
import bpy, sys, json, math
import numpy as np
sys.argv += [] ; sys.path.append("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build")
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_author.py").read().split("if __name__ ==")[0]
exec(src)
OUT = {}
sc = bpy.context.scene
def pose_at(act, f):
    arm.animation_data.action = act; sc.frame_set(f); vl.update()
FOOT = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
def loco(name, v):
    act = bpy.data.actions["CanopyScout_" + name]; n = act["jam019_frames"]
    Ps = []
    for f in range(n + 1):
        pose_at(act, f); Ps.append(eval_mesh_world())
    slides = []; per = {}
    for side in ("Left", "Right"):
        m = FOOT[side]; per[side] = []
        for f in range(n):
            a, b = Ps[f][m], Ps[f + 1][m]
            c = (a[:, 2] < SOLE_Z + 0.012) & (b[:, 2] < SOLE_Z + 0.012)
            if c.sum() < 5: continue
            dv = (b[c] - a[c]) * FPS
            vy = float(np.median(dv[:, 1])); vx = float(np.median(dv[:, 0]))
            s_ = math.hypot(vx, vy - v)   # in place: a planted foot must move back (+Y) at exactly v
            slides.append(s_); per[side].append((f, round(vy, 3), round(s_, 3)))
    seam = float(np.abs(Ps[0] - Ps[n]).max())
    acc = lambda a, b, c: float(np.abs(a - 2 * b + c).max())
    vel = acc(Ps[1], Ps[0], Ps[n - 1])                                   # second difference across the seam
    vel_in = max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, n))   # largest inside the clip
    minz = min(float(P[:, 2].min()) for P in Ps)
    hipy = [float((arm.matrix_world @ arm.pose.bones[HIP].head).y) for _ in [0]]
    sl = np.array(slides) if slides else np.array([0.0])
    return {"frames": n, "len_s": n / FPS, "ground_speed": v, "contact_samples": len(slides), "slide_p50": round(float(np.median(sl)), 4),
            "slide_p90": round(float(np.percentile(sl, 90)), 4), "slide_max": round(float(sl.max()), 4), "seam_pos_max_m": round(seam, 5),
            "seam_accel_m_per_f2": round(vel, 4), "interior_accel_max": round(vel_in, 4), "mesh_min_z": round(minz, 4)}
def com_now(): return com_from_pose()
names = [a for a in sys.argv[sys.argv.index("--") + 1:] if not a.startswith("-")] if "--" in sys.argv else []
names = names or ["Idle", "Walk", "WalkSlow", "Run", "Roll"]
speeds = {"Idle": 0.0, "Walk": 4.0, "WalkSlow": 0.88 / (33 / 30 * 0.6), "Run": 7.0}
for nm in names:
    if nm != "Roll":
        OUT[nm] = loco(nm, speeds[nm])
        if nm == "Idle":
            act = bpy.data.actions["CanopyScout_Idle"]; cs = []
            for f in range(0, 91, 3): pose_at(act, f); cs.append(com_now())
            OUT[nm]["com_sway_x_m"] = round(max(c.x for c in cs) - min(c.x for c in cs), 4)
        continue
    act = bpy.data.actions["CanopyScout_Roll"]; rows = []
    for f in range(0, 25):
        pose_at(act, f); P = eval_mesh_world(); c = com_now(); hip = arm.matrix_world @ arm.pose.bones[HIP].head
        bi = np.where(BODY)[0]; i = bi[np.argmin(P[bi, 2])]
        rows.append({"f": f, "com": [round(c.x, 3), round(c.y, 3), round(c.z, 3)], "hip": [round(hip.x, 3), round(hip.y, 3), round(hip.z, 3)],
                     "min_body_z": round(float(P[bi, 2].min()), 3), "min_hand_z": round(float(P[HANDS, 2].min()), 3), "min_hat_z": round(float(P[HAT, 2].min()), 3),
                     "lowest_group": DOM[i], "lowest_rest": [round(float(x), 2) for x in RCO[i]]})
    c0, c1 = rows[0]["com"], rows[-1]["com"]
    OUT["Roll"] = {"frames": 24, "len_s": 0.8, "com_disp": [round(c1[k] - c0[k], 3) for k in range(3)],
                   "com_max_abs_x": max(abs(r["com"][0]) for r in rows), "com_y_monotonic": all(rows[i + 1]["com"][1] <= rows[i]["com"][1] + 1e-3 for i in range(24)),
                   "hip_start_end_z": [rows[0]["hip"][2], rows[-1]["hip"][2]], "rows": rows}
print("RESULT " + json.dumps(OUT))
