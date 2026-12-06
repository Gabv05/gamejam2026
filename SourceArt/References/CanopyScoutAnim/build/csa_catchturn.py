# JAM-029: CanopyScout_LedgeCatchTurn (one-shot, in place). Walk-off edge catch: frame 0 = Fall f0 turned 180 deg (facing away from the wall,
# edge behind), the body turns 180 deg about the vertical axis toward the wall, arms sweep up, both palms slap flat onto the ledge top,
# last frame = LedgeHang f0 exactly (same spec, same solver).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_catchturn.py -- [--nosave] [--metrics] [--mirror]
# Same rig/solver/ledge contract as JAM-019 Batch 3 (csa_batches.py): Blender armature space forward -Y, left +X, up +Z; wall face y = -0.17,
# ledge top z = 1.80 above the soles. Clip space = wall space: the clip ENDS facing the wall (-Y). The turn is baked into the pose:
# the hip (the only child of CC_Base_BoneRoot) gets an extra yaw PSI(f) about the vertical axis through the root origin, applied after the
# body-frame solve, so every child bone keeps its local rotation (the turn itself adds no limb or spine twist).
# TURN = +1: PSI goes -180 -> 0 deg (counter-clockwise seen from above = the character turns to its own LEFT). --mirror gives TURN = -1.
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_batches.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
NAME = "LedgeCatchTurn"
N = 14                                   # 0.467 s at 30 fps
TURN = -1 if "--mirror" in ARGS else 1
# body yaw relative to the wall-facing clip frame, deg (monotone cubic, no overshoot): slow out of the fall, fast mid-turn, settles as the hands land
PSI_K = [(0, -180.0), (2, -172.0), (5, -128.0), (8, -52.0), (10, -14.0), (11, -5.0), (12, -1.0), (14, 0.0)]
def PSI(f): return R(TURN * monotone(PSI_K, f))
# the head and chest lead the hips into the turn (deg, + = toward the turn), back to 0 before the catch
LEAD_HEAD = [(0, 0.0), (3, 28.0), (6, 30.0), (8, 16.0), (10, 4.0), (12, 0.0), (14, 0.0)]
LEAD_CHEST = [(0, 0.0), (3, 10.0), (6, 12.0), (8, 6.0), (10, 1.0), (12, 0.0), (14, 0.0)]
# Root-path contract handed to the scripter (assumed, drives the review block and the moving-ledge metrics): at f0 the root has just left the edge,
# soles at ledge-top height, root WALK_OFF m out from the wall face; the code brings the root to the hang position (wall 0.17 m, top 1.80 m above
# the soles) by the slap frame CONTACT with a smoothstep, then holds it. In clip space the ledge moves toward and up past the body.
CONTACT = 11
WALK_OFF = 0.40                          # CharacterController radius (Player.prefab): the centre is about this far past the edge when it drops
# small clip-space drift of the whole body away from the approaching wall mid-turn (the leading left hip swings toward it); 0 at f0 and from CONTACT on
SHIFT_K = [(0, 0.0), (4, 0.0), (7, 0.05), (9, 0.035), (CONTACT, 0.0), (14, 0.0)]
def SHIFT(f): return Vector((0.0, keyed_val(SHIFT_K, f), 0.0))
def BLOCK(f):
    t = smooth(f / CONTACT); return lerp(-WALK_OFF, WALL_Y, t), lerp(0.0, TOP_Z, t)

def ct_keys():
    lh = LHANG0
    def legs(l, r, pl, pr, ko=0.2):
        return {"Left": {"ankle": Vector(l), "pitch": R(pl), "toe_flat": False, "knee_out": ko},
                "Right": {"ankle": Vector(r), "pitch": R(pr), "toe_flat": False, "knee_out": ko}}
    def up_arms(abd, sw, el, shrug, curl, wrist=R(-8)):
        return {sd: armp(abd, sw, el, shrug=shrug, wrist=wrist, curl=curl, hand_w=0.0) for sd in ("Left", "Right")}   # hand_w 0: the flat-palm orientation blends in from 0 (missing key = held at the next key's value)
    def reach(lift, ikw, hw, shrug, open_):
        return {sd: dict(ledge_arm(sd, PALM0[sd], ikw=ikw, hw=hw, lift=lift, shrug=shrug, open_=open_), palm_c=Vector(PALM0[sd]), lift=lift) for sd in ("Left", "Right")}
    f0 = lerp_spec(FALL0, FALL0, 0.0)
    # f3: arms start up and forward out of the fall spread, legs come under the body, chest arches a little
    f3 = {"hips_off": (0.0, 0.0, 0.0), "hips_rot": (0, R(-4), 0), "spine": (0, R(-3), 0), "chest": (0, R(-5), 0), "head": (0, R(-10), 0),
          "arms": up_arms(R(118), R(30), R(40), R(10), 0.30),
          "legs": legs((0.11, -0.10, 0.27), (-0.11, -0.02, 0.21), 20, 28, 0.18)}
    # f6: mid-turn (side-on to the wall), both arms overhead, slightly forward, elbows soft, hands opening; head looks up and ahead into the turn
    f6 = {"hips_off": (0.0, 0.01, 0.03), "hips_rot": (0, R(-5), 0), "spine": (0, R(-4), 0), "chest": (0, R(-7), 0), "head": (0, R(-22), 0),
          "arms": up_arms(R(134), R(52), R(28), R(24), 0.12, wrist=R(-14)),
          "legs": legs((0.08, 0.04, 0.22), (-0.10, 0.08, 0.18), 22, 26, 0.06)}
    # f9: facing the wall, hands above the ledge top (10 cm), palms turning down; IK targets in wall space
    f9 = {"hips_off": (0.0, 0.025, lh["hips_off"][2] + 0.09), "hips_rot": (0, R(-5), 0), "spine": (0, R(-3), 0), "chest": (0, R(-4), 0), "head": (0, R(-22), 0),
          "arms": reach(0.05, 0.85, 0.7, R(18), 0.9),
          "legs": legs((0.09, 0.10, 0.22), (-0.10, 0.12, 0.19), 20, 24, 0.12)}
    # f11: slap: both palms flat on the top; legs swing back under the body from the catch
    f11 = {"hips_off": (0.0, 0.03, lh["hips_off"][2] + 0.005), "hips_rot": (0, R(-6), 0), "spine": (0, R(-3), 0), "chest": (0, R(-3), 0), "head": (0, R(-14), 0),
           "arms": reach(0.0, 1.0, 1.0, R(20), 1.0),
           "legs": legs((0.095, 0.095, 0.142), (-0.095, 0.10, 0.132), 17, 20, 0.25)}
    return [(0, f0), (3, f3), (6, f6), (9, f9), (11, f11), (N, lh)]

def ct_spec(f):
    """Body-frame spec at frame f (as if already facing the wall); PSI(f) is applied after the solve."""
    if f >= N: return lerp_spec(LHANG0, LHANG0, 0.0)
    if f <= 0: return lerp_spec(FALL0, FALL0, 0.0)
    sp = keyed(KC, f); psi = PSI(f)
    lh_, lc_ = R(TURN * keyed_val(LEAD_HEAD, f)), R(TURN * keyed_val(LEAD_CHEST, f))
    for k, lead in (("spine", lc_ * 0.5), ("chest", lc_)):
        v = sp[k]; sp[k] = (v[0] + lead, v[1], v[2])
    v = sp["head"]; sp["head"] = (v[0] + lh_ + lc_ * 1.5, v[1], v[2])        # head is world-stabilised (head_rel 0): add the chest's lead too
    qi = qz(-psi)
    for sd in ("Left", "Right"):
        a = sp["arms"][sd]
        if a.get("palm_c") is not None and a.get("ik") is not None:      # wall-space palm target, rotated into the body frame
            tgt = flat_wrist(sd, Vector(a["palm_c"]) + Vector((0, 0, a.get("lift", 0.0) or 0.0)))
            a["ik"] = qi @ tgt
            a["hand_D"] = qi @ FLAT[sd][0]
    return sp

SHIFT_NOW = [Vector()]
def solve_turn(spec, psi):
    pose, D, P = solve(spec)
    q = qz(psi); par = PARENT[HIP]
    Dh = q @ D[HIP]; Ph = q @ P[HIP] + SHIFT_NOW[0]
    Q = D[par].inverted() @ Dh
    pose[HIP] = ((RR[HIP].inverted() @ Q @ RR[HIP]).normalized(), RR[HIP].inverted() @ (Ph - HEAD[HIP]))
    Dw = {k: (v if k == par else q @ v) for k, v in D.items()}
    Pw = {k: (v if k == par else q @ v + SHIFT_NOW[0]) for k, v in P.items()}
    return pose, Dw, Pw

def build():
    aname = "CanopyScout_" + NAME + ("Mirror" if TURN < 0 else "")
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = {"arm": 0.0, "leg": 0.0}
    for f in range(0, N + 1):
        spec = ct_spec(f); SHIFT_NOW[0] = SHIFT(f); pose, _, _ = solve_turn(spec, PSI(f))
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
    act.frame_range = (0, N); act.use_frame_range = True
    try: act.use_cyclic = False
    except Exception: pass
    act["jam019_loop"] = 0; act["jam019_frames"] = N
    act["jam029_turn"] = "left (CCW from above)" if TURN > 0 else "right (CW from above)"
    act["jam029_block"] = json.dumps([[round(v, 4) for v in BLOCK(f)] for f in range(N + 1)])
    act["jam029_yaw_deg"] = json.dumps([round(math.degrees(PSI(f)), 2) for f in range(N + 1)])
    return act, over

# ---------------- metrics ----------------
ARMV = np.array([any(k in d for k in ("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow", "UpperarmTwist02")) for d in DOM])
TORSO = np.array([any(k in d for k in ("Hip", "Pelvis", "Waist", "Spine", "Neck", "Head", "Thigh", "Calf", "Knee", "Ribs", "Breast")) for d in DOM]) & ~HAT
def body_clear(P):
    T = P[TORSO]; kd = kdtree.KDTree(len(T))
    for i, p in enumerate(T): kd.insert(p, i)
    kd.balance()
    dg = bpy.context.evaluated_depsgraph_get(); me = mesh.evaluated_get(dg).data
    Nn = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("normal", Nn); Nn = Nn.reshape(-1, 3)[TORSO]
    A = P[ARMV]; names = DOM[ARMV]; best = (-1.0, None)
    for j, p in enumerate(A):
        co, i, d = kd.find(p)
        if d < 0.04:
            dep = -float(np.dot(p - np.array(co), Nn[i]))
            if dep > best[0]: best = (dep, (names[j], DOM[TORSO][i]))
    return best
def hat_arm(P):
    """Arm/hand verts inside the hat/braid region (rigid accessories): depth via nearest hat vertex normal."""
    T = P[HAT]; kd = kdtree.KDTree(len(T))
    for i, p in enumerate(T): kd.insert(p, i)
    kd.balance()
    dg = bpy.context.evaluated_depsgraph_get(); me = mesh.evaluated_get(dg).data
    Nn = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("normal", Nn); Nn = Nn.reshape(-1, 3)[HAT]
    best = -1.0
    for p in P[ARMV]:
        co, i, d = kd.find(p)
        if d < 0.03: best = max(best, -float(np.dot(p - np.array(co), Nn[i])))
    return best
WALL_Y_, TOPZ_ = -0.17, 1.80
def block_pen(P, mask, wy=WALL_Y_, tz=TOPZ_):
    V = P[mask]; inside = (V[:, 1] < wy) & (V[:, 2] < tz)
    if not inside.any(): return 0.0, None
    dep = np.minimum(wy - V[inside, 1], tz - V[inside, 2]); k = int(np.argmax(dep))
    return float(dep[k]), DOM[mask][inside][k]
HSIDE = {sd: HANDS & np.array([("_%s_" % sd[0]) in d for d in DOM]) for sd in ("Left", "Right")}
def to_unity(v): return [round(-v[0], 4), round(v[2], 4), round(-v[1], 4)]

def metrics(act):
    sc = bpy.context.scene; arm.animation_data.action = act; rows = []; Ps = []
    for f in range(N + 1):
        sc.frame_set(f); vl.update(); P = eval_mesh_world(); Ps.append(P)
        wy, tz = BLOCK(f)
        bp, bw = block_pen(P, ~(HANDS | HAT), wy, tz); hp, hw = block_pen(P, HANDS, wy, tz); tp, tw = block_pen(P, HAT, wy, tz)
        fbp, fbw = block_pen(P, ~(HANDS | HAT)); fhp, _ = block_pen(P, HANDS); ftp, _ = block_pen(P, HAT)
        bd, who = body_clear(P)
        r = {"f": f, "psi_deg": round(math.degrees(PSI(f)), 2), "block": [round(wy, 3), round(tz, 3)], "pen_body_cm": round(bp * 100, 2), "body_who": bw, "pen_hands_cm": round(hp * 100, 2), "hands_who": hw,
             "pen_hat_braid_cm": round(tp * 100, 2), "fixed_pen_body_cm": round(fbp * 100, 2), "fixed_body_who": fbw, "fixed_pen_hands_cm": round(fhp * 100, 2), "fixed_pen_hat_braid_cm": round(ftp * 100, 2),
             "arm_body_cm": round(bd * 100, 2), "arm_who": who, "arm_hat_cm": round(hat_arm(P) * 100, 2)}
        for sd in ("Left", "Right"):
            V = P[HSIDE[sd]]; over_top = V[:, 1] < wy
            r["palm_gap_" + sd] = round(float(V[over_top, 2].min() - tz) * 100, 2) if over_top.any() else None
            r["wrist_" + sd] = to_unity(arm.pose.bones[S(sd, "Hand")].head)
        rows.append(r)
    lh = bpy.data.actions["CanopyScout_LedgeHang"]; arm.animation_data.action = lh; sc.frame_set(0); vl.update(); PH = eval_mesh_world()
    fa = bpy.data.actions["CanopyScout_Fall"]; arm.animation_data.action = fa; sc.frame_set(0); vl.update(); PF = eval_mesh_world()
    PF180 = PF * np.array([-1.0, -1.0, 1.0])     # Fall f0 rotated 180 deg about the vertical axis through the root
    arm.animation_data.action = act
    acc = [float(np.abs(Ps[f + 1] - 2 * Ps[f] + Ps[f - 1]).max()) for f in range(1, N)]
    for f in range(N):
        st = np.linalg.norm(Ps[f + 1] - Ps[f], axis=1); k = int(np.argmax(st)); rows[f]["step_m"] = round(float(st[k]), 3); rows[f]["step_who"] = DOM[k]
    vel = [float(np.linalg.norm(Ps[f + 1] - Ps[f], axis=1).max()) for f in range(N)]
    first = {sd: next((r["f"] for r in rows if r["palm_gap_" + sd] is not None and r["palm_gap_" + sd] < 0.5), None) for sd in ("Left", "Right")}
    out = {"frames": N, "len_s": round(N / FPS, 4), "turn": TURN, "psi_deg": [r["psi_deg"] for r in rows],
           "end_vs_ledgehang0_mm": round(float(np.abs(Ps[N] - PH).max()) * 1000, 3),
           "f0_vs_fall0_rot180_mm": round(float(np.abs(Ps[0] - PF180).max()) * 1000, 3),
           "palm_gap_end_cm": {sd: rows[N]["palm_gap_" + sd] for sd in ("Left", "Right")}, "first_contact_f": first,
           "wrists_end_unity": {sd: rows[N]["wrist_" + sd] for sd in ("Left", "Right")},
           "moving_ledge": {k: (max(r[k] for r in rows), max(rows, key=lambda r: r[k])["f"]) for k in ("pen_body_cm", "pen_hands_cm", "pen_hat_braid_cm")},
           "moving_ledge_body_who": max(rows, key=lambda r: r["pen_body_cm"])["body_who"],
           "fixed_ledge": {k: (max(r[k] for r in rows), max(rows, key=lambda r: r[k])["f"]) for k in ("fixed_pen_body_cm", "fixed_pen_hands_cm", "fixed_pen_hat_braid_cm")},
           "max_arm_body_cm": max(r["arm_body_cm"] for r in rows), "arm_body_f": max(rows, key=lambda r: r["arm_body_cm"])["f"], "arm_body_who": max(rows, key=lambda r: r["arm_body_cm"])["arm_who"],
           "max_arm_hat_cm": max(r["arm_hat_cm"] for r in rows), "arm_hat_f": max(rows, key=lambda r: r["arm_hat_cm"])["f"],
           "max_vertex_step_m": round(max(vel), 4), "max_vertex_accel_mm": round(max(acc) * 1000, 1)}
    out["rows"] = rows
    return out

if __name__ == "__main__" or True:
    prepare()
    KC = ct_keys()
    act, over = build()
    REP = {NAME: {"action": act.name, "frames": N, "overreach_m": {k: round(v, 4) for k, v in over.items()}}}
    if "--metrics" in ARGS:
        M = metrics(act)
        os.makedirs("/private/tmp/claude-501/s/306865719138/scratchpad/j29", exist_ok=True)
        json.dump(M, open("/private/tmp/claude-501/s/306865719138/scratchpad/j29/metrics%s.json" % ("_mirror" if TURN < 0 else ""), "w"), indent=1, default=str)
        REP["metrics"] = {k: v for k, v in M.items() if k != "rows"}
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py", "csa_catchturn.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REP, default=str))
