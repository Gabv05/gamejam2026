# JAM-028: Canopy Scout wall-run clips (WallRunLeft/Right loops, WallJumpLeft/Right one-shots). In place, no root motion.
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_wallrun.py -- [Clip ...] [--nosave] [--metrics]
# Same rig/solver/conventions as JAM-019/022 (csa_solver.py, csa_author.py, csa_rope.py, csa_batches.py). Blender armature space: forward -Y, left +X, up +Z.
# Wall contract: a vertical plane x = s * WALL (s = +1 wall on the character's LEFT, -1 on the RIGHT), WALL measured from the frame-0 body centre
# (centre of mass, = the Unity root when XZ is baked "Based Upon Center of Mass"). The code moves the body along the wall (-Y) at V m/s,
# so a planted foot moves back (+Y) at exactly V in clip space while its wall-most point stays on the plane.
# Lean: the body axis is rolled ROLL off vertical with the feet INTO the wall and the head out (the wall is the running surface).
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_batches.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
K.POST_ARMS = finger_hook
DEF["foot_rel"] = (0.0, 0.0); DEF["foot_rel_w"] = 0.0

WALL = 0.50          # root (frame-0 body centre) to wall plane, m. Capsule radius is 0.40.
V = 6.5              # wall-run speed (WallRun.md)
WR_N = 18            # 0.6 s at 30 fps, two steps
DUTY = 0.24          # each foot on the wall 28% of the cycle (~5 frames)
ROLL = R(28)         # body axis off vertical, feet into the wall
LEAN = R(10)         # forward lean
ZA = 0.30            # ankle height on the wall (above the root sole level)
YC = -0.02           # stance centre (y)
BODY_Z = -0.06       # hips drop vs rest (bent-knee run)
XH = {"v": 0.0}      # hips x (solved so the frame-0 COM sits at x = 0)
CORR = {}            # (clip, frame, side) -> ankle x correction (wall-most foot vertex onto the plane)
CORRF = {}           # (clip, frame, side) -> flex correction: a planted foot keeps its mid-stance world orientation (no roll about the ankle = no slide)
FREF = {}
FOOT = {sd: np.array([("_%s_" % sd[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for sd in ("Left", "Right")}
STRIKE, TOEOFF = R(-12), R(34)   # foot flex at strike (toes up) and toe-off (pointed), relative to the shin

def wall_sides(s):
    return ("Left", "Right") if s > 0 else ("Right", "Left")    # (wall-side, far-side)

def wr_foot(p, s, side_x):
    """Ankle target and flex for one leg at cycle phase p (0 = strike)."""
    p = p % 1.0; T = WR_N / FPS; sweep = V * T * DUTY
    yf = YC - sweep / 2; yb = YC + sweep / 2; xw = s * WALL
    if p < DUTY:
        t = p / DUTY
        flex = 0.0
        return Vector((xw - s * 0.07, yf + sweep * t, ZA)), flex, True
    u = (p - DUTY) / (1 - DUTY); sw = (1 - DUTY) * T
    m0 = V * sw * 0.6; m1 = V * sw * 0.2
    h00 = 2*u**3 - 3*u**2 + 1; h10 = u**3 - 2*u**2 + u; h01 = -2*u**3 + 3*u**2; h11 = u**3 - u**2
    y = h00 * yb + h10 * m0 + h01 * yf + h11 * m1 + 0.10 * math.sin(math.pi * u) * (1 - u) * 1.6
    x = xw - s * (0.07 + side_x * math.sin(math.pi * u))       # foot comes off the wall during the swing
    z = ZA + 0.16 * math.sin(math.pi * u ** 0.8) - 0.04 * math.sin(2 * math.pi * u)
    flex = lerp(TOEOFF, STRIKE, smooth(u)) + R(25) * math.sin(math.pi * u)
    return Vector((x, y, z)), flex, False

def wr_spec(p, s, clip=None, f=None):
    ws, fs = wall_sides(s); c = math.cos(2 * math.pi * p); cfg = loco_cfg("Run"); cfg["arm"] = R(40)
    legs = {}
    for side, ph, sx in ((ws, 0.0, 0.16), (fs, 0.5, 0.24)):
        A, flex, st = wr_foot(p + ph, s, sx)
        if clip is not None: A.x += CORR.get((clip, f, side), 0.0); flex += CORRF.get((clip, f, side), 0.0)
        sgn = 1 if side == "Left" else -1
        legs[side] = {"ankle": A, "pitch": 0.0, "yaw": 0.0, "foot_rel": (flex, 0.0), "foot_rel_w": 1.0, "toe_flat": False, "toe_rel": R(-10) if st else 0.0,
                      "knee_out": 0.10 if side == ws else -0.05, "pole_z": 0.25, "stance": st}
    bob = 0.03 * math.cos(4 * math.pi * (p - DUTY / 2)); th = 2 * math.pi * (p - 0.05)
    yaw = R(7) * c
    arms = {ws: loco_arm(cfg, -1, th, R(28)), fs: loco_arm(cfg, 1, th, R(16))}
    arms[ws]["shrug"] = R(8); arms[ws]["elbow"] = arms[ws]["elbow"] - R(10)
    return {
        "hips_off": (XH["v"] * s, 0.0, BODY_Z + bob),
        "hips_rot": (-s * yaw, LEAN, -s * ROLL),
        "spine": (s * yaw * 1.1, R(4) + R(2) * math.cos(4 * math.pi * p), s * R(3)),     # chest rolls back a little toward upright
        "chest": (s * yaw * 0.9, R(3), s * R(2)),
        "head": (0, R(-4), s * R(-6)), "head_rel": 0.25,                                  # head up, looking along the run, slightly tilted into the lean
        "arms": arms, "legs": legs,
    }

def com_x0():
    XH["v"] = 0.0
    for it in range(5):
        c = com_of(wr_spec(0.0, 1)); XH["v"] -= c.x
    return c

def solve_contacts(clip, s, fn, frames):
    """Per frame: move each planted ankle along x until the foot's wall-most vertex is on the plane; swing feet only pushed out of the wall."""
    rep = {}
    lock = clip.startswith("WallRun")
    if lock:   # mid-stance frames first: they define each foot's planted world orientation
        st = {sd: [f for f in frames if fn(f)["legs"][sd].get("stance")] for sd in ("Left", "Right")}
        mids = [sorted(v)[len(v) // 2] for v in st.values()]
        frames = mids + [f for f in frames if f not in mids]
    for f in frames:
        for it in range(8):
            sp = fn(f); pose, Dq, Pb = solve(sp); apply_pose(pose); P = eval_mesh_world(); done = True
            if lock:
                for side in ("Left", "Right"):
                    if not sp["legs"][side].get("stance"): continue
                    ft = S(side, "Foot"); fw = Dq[ft] @ Vector((0, -1, 0)); key = (clip, side)
                    if f in mids and key not in FREF: FREF[key] = fw.copy(); continue
                    if key not in FREF: continue
                    hn = (Pb[S(side, "Calf")] - Pb[S(side, "Thigh")]).cross(Pb[ft] - Pb[S(side, "Calf")]).normalized()
                    a = fw - fw.dot(hn) * hn; b = FREF[key] - FREF[key].dot(hn) * hn
                    ang = math.atan2(a.cross(b).dot(hn), a.dot(b))
                    if abs(ang) > R(0.05): CORRF[(clip, f, side)] = CORRF.get((clip, f, side), 0.0) + ang; done = False
            for side in ("Left", "Right"):
                lg = sp["legs"][side]
                if lg.get("stance") is None: continue
                gap = s * wall_at(clip, f) - (P[FOOT[side], 0].max() if s > 0 else P[FOOT[side], 0].min())
                if lg["stance"] or (gap * s) < 0:
                    if abs(gap) > 2e-4:
                        CORR[(clip, f, side)] = CORR.get((clip, f, side), 0.0) + gap; done = False
            if done: break
        rep[f] = it
    return rep

# ---------------- wall jump: push off with the wall-side leg, turn away, arms up, end on FallLeap f0 ----------------
WJ_N = 12
WJ_P0 = DUTY * 0.45     # jump starts mid-stance of the wall-side foot
KICK = 5.0              # WallRun.md: wall jump = wall normal * 5 m/s (+ up 6.5); in clip space the wall recedes at KICK from frame 0
WJ_CONTACT = 1          # last frame the pushing foot is on the (receding) wall
def wall_at(clip, f):
    return WALL + (KICK * f / FPS if clip.startswith("WallJump") else 0.0)
def wj_keys(s):
    ws, fs = wall_sides(s)
    base = "WallRun" + ("Left" if s > 0 else "Right")
    f0 = wr_spec(WJ_P0, s, None, None)
    for sd in ("Left", "Right"):   # carry the run's solved planted-foot corrections at that phase (nearest frame)
        fr = int(round(WJ_P0 * WR_N)) if sd == ws else None
        if fr is not None:
            A = Vector(f0["legs"][sd]["ankle"]); A.x += CORR.get((base, fr, sd), 0.0); f0["legs"][sd]["ankle"] = A
            f0["legs"][sd]["foot_rel"] = (CORRF.get((base, fr, sd), 0.0), 0.0)
        else: f0["legs"][sd]["stance"] = None
    A0 = Vector(f0["legs"][ws]["ankle"])
    # f1 push: the wall leg extends onto the receding wall (toe pointing), body starts to come upright and turn away, arms start up
    f1 = lerp_spec(f0, f0, 0.0)
    f1["legs"][ws].update(ankle=A0 + Vector((s * KICK / FPS, V / FPS, 0.02)), foot_rel=(R(30), 0.0), stance=True)
    f1["legs"][fs].update(ankle=Vector(f0["legs"][fs]["ankle"]).lerp(Vector((s * 0.10, -0.30, 0.60)), 0.5), stance=None)
    f1["hips_rot"] = (-s * R(4), R(9), -s * R(22)); f1["hips_off"] = (f0["hips_off"][0], 0.0, BODY_Z + 0.02)
    f1["arms"] = {ws: armp(R(45), R(70), R(50), shrug=R(10)), fs: armp(R(35), R(80), R(45), shrug=R(10))}
    # f3: off the wall, wall leg trailing, far knee driving up, arms swinging up
    f3 = lerp_spec(f1, f1, 0.0)
    f3["legs"][ws].update(ankle=Vector((s * 0.20, 0.30, 0.46)), foot_rel=(R(38), 0.0), stance=None)
    f3["legs"][fs].update(ankle=Vector((-s * 0.02, -0.30, 0.58)), foot_rel=(R(12), 0.0), stance=None)
    f3["hips_rot"] = (-s * R(10), R(7), -s * R(10)); f3["hips_off"] = (0.0, 0.0, BODY_Z + 0.04)
    f3["spine"] = (-s * R(3), R(0), 0); f3["chest"] = (-s * R(3), R(-3), 0); f3["head"] = (s * R(4), R(-8), 0)
    f3["arms"] = {ws: armp(R(-28), R(125), R(40), shrug=R(16), wrist=R(-8)), fs: armp(R(-26), R(130), R(35), shrug=R(16), wrist=R(-8))}   # abd < 0 above horizontal = out to the side
    # f6: airborne, turned away from the wall, arms high
    f6 = {"hips_off": (0.0, 0.0, 0.0), "hips_rot": (-s * R(14), R(6), -s * R(3)), "spine": (-s * R(4), R(-3), 0), "chest": (-s * R(3), R(-5), 0),
          "head": (s * R(6), R(-8), 0), "head_rel": 0.2,
          "arms": {ws: armp(R(-55), R(150), R(30), shrug=R(18), wrist=R(-8)), fs: armp(R(-52), R(152), R(28), shrug=R(18), wrist=R(-8))},
          "legs": {ws: {"ankle": av(s * 0.12, 0.36, 0.50), "pitch": R(40), "toe_flat": False, "knee_out": 0.08, "foot_rel": (R(30), 0.0), "foot_rel_w": 0.5},
                   fs: {"ankle": av(-s * 0.10, -0.30, 0.46), "pitch": R(10), "toe_flat": False, "knee_out": 0.08, "foot_rel": (R(10), 0.0), "foot_rel_w": 0.5}}}
    return [(0, f0), (1, f1), (3, f3), (6, f6), (WJ_N, FALLLEAP0)]

KW = {}
def wj_spec(clip, s, f):
    sp = keyed(KW[clip], f)
    ws = wall_sides(s)[0]
    for sd in ("Left", "Right"): sp["legs"][sd]["stance"] = True if (sd == ws and f <= WJ_CONTACT) else None
    if f <= WJ_CONTACT:
        A = Vector(sp["legs"][ws]["ankle"]); A.x += CORR.get((clip, f, ws), 0.0); sp["legs"][ws]["ankle"] = A
    return sp

CLIPS_W = {
    "WallRunLeft": dict(frames=WR_N, loop=True, s=1),
    "WallRunRight": dict(frames=WR_N, loop=True, s=-1),
    "WallJumpLeft": dict(frames=WJ_N, loop=False, s=1),
    "WallJumpRight": dict(frames=WJ_N, loop=False, s=-1),
}
def clip_fn(name):
    s = CLIPS_W[name]["s"]
    if name.startswith("WallRun"): return lambda f: wr_spec(f / WR_N, s, name, f)
    return lambda f: wj_spec(name, s, f)

def build_w(name):
    clip = CLIPS_W[name]; n = clip["frames"]; aname = "CanopyScout_" + name; fn = clip_fn(name)
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = {"arm": 0.0, "leg": 0.0}
    for f in range(0, n + 1):
        ff = 0 if (clip["loop"] and f == n) else f
        spec = fn(ff); pose, _, _ = solve(spec)
        for k, v in spec["_over"].items():
            kk = "arm" if k.endswith("Arm") else "leg"; over[kk] = max(over[kk], v)
        for bn, (q, loc) in pose.items():
            pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
            if bn in prev and prev[bn].dot(q) < 0: q = -q
            prev[bn] = q
            pb.rotation_quaternion = q; pb.keyframe_insert("rotation_quaternion", frame=f, group=bn)
            if bn == HIP: pb.location = loc; pb.keyframe_insert("location", frame=f, group=bn)
            else: pb.location = (0, 0, 0)
    for fc in act.fcurves:
        for k in fc.keyframe_points: k.interpolation = "LINEAR"
    act.frame_range = (0, n); act.use_frame_range = True
    try: act.use_cyclic = clip["loop"]
    except Exception: pass
    act["jam019_loop"] = int(clip["loop"]); act["jam019_frames"] = n
    act["jam028_wall_x_blender"] = clip["s"] * WALL; act["jam028_speed"] = V
    return act, over

# ---------------- metrics ----------------
ARMV = np.array([any(k in d for k in ("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow", "UpperarmTwist02")) for d in DOM])
TORSO = np.array([any(k in d for k in ("Hip", "Pelvis", "Waist", "Spine", "Neck", "Head", "Thigh", "Calf", "Knee", "Ribs", "Breast")) for d in DOM]) & ~HAT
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

def metrics(name):
    clip = CLIPS_W[name]; s = clip["s"]; n = clip["frames"]; fn = clip_fn(name)
    act = bpy.data.actions["CanopyScout_" + name]; arm.animation_data.action = act
    sc = bpy.context.scene; Ps = []; rows = []
    for f in range(n + 1):
        sc.frame_set(f); vl.update(); P = eval_mesh_world(); Ps.append(P)
        sp = fn(0 if (clip["loop"] and f == n) else f)
        r = {"f": f}
        Wf = wall_at(name, f); r["wall"] = round(Wf, 3)
        for sd in ("Left", "Right"):
            wm = (P[FOOT[sd], 0] * s).max()
            r[sd] = {"gap_cm": round((Wf - wm) * 100, 2), "stance": sp["legs"][sd].get("stance")}
        pen = (P[:, 0] * s - Wf); k = int(np.argmax(pen)); r["pen_cm"] = round(float(max(0.0, pen[k])) * 100, 2); r["pen_who"] = DOM[k] if pen[k] > 0 else None
        nf = ~(FOOT["Left"] | FOOT["Right"]); pn = (P[nf, 0] * s - Wf).max(); r["pen_nonfoot_cm"] = round(float(max(0.0, pn)) * 100, 2)
        bd, who = body_clear(P); r["arm_body_cm"] = round(bd * 100, 2); r["arm_who"] = who
        r["min_z"] = round(float(P[BODY, 2].min()), 3)
        rows.append(r)
    # planted-foot slide: wall-contact vertices (within 1 cm of the plane in consecutive frames) should move +Y at V and not in Z
    slides = []
    for sd in ("Left", "Right"):
        m = FOOT[sd]
        for f in range(n):
            if not rows[f][sd]["stance"] or not rows[f + 1][sd]["stance"]: continue
            a, b = Ps[f][m], Ps[f + 1][m]
            c = ((wall_at(name, f) - a[:, 0] * s) < 0.01) & ((wall_at(name, f + 1) - b[:, 0] * s) < 0.01)
            if c.sum() < 3: continue
            dv = (b[c] - a[c]) * FPS
            dv[:, 0] -= s * (KICK if name.startswith("WallJump") else 0.0)   # contact follows the receding wall
            slides.append((sd, f, round(float(math.hypot(math.hypot(np.median(dv[:, 1]) - V, np.median(dv[:, 2])), np.median(dv[:, 0]))), 3)))
    contact = {sd: [r["f"] for r in rows if r[sd]["stance"]] for sd in ("Left", "Right")}
    dev = [abs(r[sd]["gap_cm"]) for r in rows for sd in ("Left", "Right") if r[sd]["stance"]]
    out = {"frames": n, "len_s": round(n / FPS, 4), "loop": clip["loop"], "wall_x_blender": s * WALL, "contact_frames": contact,
           "contact_dev_cm_max": max(dev) if dev else None, "max_pen_cm": max(r["pen_cm"] for r in rows),
           "max_pen_who": max(rows, key=lambda r: r["pen_cm"])["pen_who"], "max_pen_nonfoot_cm": max(r["pen_nonfoot_cm"] for r in rows),
           "max_arm_body_cm": max(r["arm_body_cm"] for r in rows), "arm_body_who": max(rows, key=lambda r: r["arm_body_cm"])["arm_who"],
           "slide": {"samples": len(slides), "max_m_s": max([x[2] for x in slides]) if slides else None, "p50_m_s": float(np.median([x[2] for x in slides])) if slides else None},
           "min_body_z": min(r["min_z"] for r in rows)}
    if clip["loop"]:
        acc = lambda a, b, c: float(np.abs(a - 2 * b + c).max())
        out.update(seam_pos_mm=round(float(np.abs(Ps[0] - Ps[n]).max()) * 1000, 3), seam_accel_mm=round(acc(Ps[1], Ps[0], Ps[n - 1]) * 1000, 2),
                   interior_accel_max_mm=round(max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, n)) * 1000, 2))
    else:
        # end pose vs FallLeap frame 0
        fl = bpy.data.actions["CanopyScout_FallLeap"]; arm.animation_data.action = fl; sc.frame_set(0); vl.update(); PF = eval_mesh_world()
        out["end_vs_fallleap0_mm"] = round(float(np.abs(Ps[n] - PF).max()) * 1000, 2)
        arm.animation_data.action = act
    sc.frame_set(0); vl.update(); out["com_f0"] = [round(v, 4) for v in com_from_pose()]
    out["rows"] = rows
    return out

if __name__ == "__main__" or True:
    FALLLEAP0 = fallleap_spec(0.0)
    names = [a for a in ARGS if not a.startswith("-")] or list(CLIPS_W)
    REP = {"com_f0_initial": [round(v, 4) for v in com_x0()], "hips_x": round(XH["v"], 4)}
    order = [n for n in ("WallRunLeft", "WallRunRight", "WallJumpLeft", "WallJumpRight") if n in names]
    for nm in order:
        s = CLIPS_W[nm]["s"]
        if nm.startswith("WallRun"):
            REP["it_" + nm] = solve_contacts(nm, s, clip_fn(nm), range(WR_N))
        else:
            base = "WallRun" + nm[8:]
            if not any(k[0] == base for k in CORR): solve_contacts(base, s, clip_fn(base), range(WR_N))
            KW[nm] = wj_keys(s)
            REP["it_" + nm] = solve_contacts(nm, s, clip_fn(nm), range(0, WJ_CONTACT + 1))
    for nm in order:
        act, over = build_w(nm)
        REP[nm] = {"frames": CLIPS_W[nm]["frames"], "loop": CLIPS_W[nm]["loop"], "overreach_m": {k: round(v, 4) for k, v in over.items()}}
    if "--metrics" in ARGS:
        M = {nm: metrics(nm) for nm in order}
        json.dump(M, open("/private/tmp/claude-501/s/306865719138/scratchpad/j28/metrics.json", "w"), indent=1, default=str)
        REP["metrics"] = {k: {kk: vv for kk, vv in v.items() if kk != "rows"} for k, v in M.items()}
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py", "csa_wallrun.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REP, default=str))
