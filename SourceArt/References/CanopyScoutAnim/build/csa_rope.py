# JAM-022: Canopy Scout rope clips (RopeGrab, RopeHang, RopeSwingForward, RopeSwingBack, RopeRelease, RopeCatch).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_rope.py [-- --nosave]
# Same rig/solver/conventions as Batch 1 (csa_solver.py, csa_author.py). Blender armature space: forward -Y, left +X, up +Z.
# Grip contract: both hands close on ONE vertical rope line x = 0, y = YR; right hand on top, left below, HAND_SEP apart.
# The grip point G = (0, YR, ZG) (midpoint of the two hands' rope-centre points) is identical in every grip frame;
# the body is posed relative to G (rotated about G for the swing poses) and the arms are solved by IK onto fixed hand frames.
# In place: no root motion (the armature root CC_Base_BoneRoot is never keyed; CC_Base_Hip carries the pose).
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_author.py").read().split("if __name__ ==")[0]
exec(src)
from mathutils import Vector, Quaternion, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROPE_R = 0.020          # rope radius (4 cm three-strand hemp, Assets/Contact Sheets/Rope.png; Lewis 2026-12-05)
HAND_SEP = 0.11         # vertical distance between the two hands' rope points
GRIP_H, GRIP_N = 0.066, 0.054   # rope centre in the rest hand frame: along the hand (wrist->knuckles), off the palm (palm normal)
BETA = R(35)            # rope runs obliquely across the palm (index knuckle -> heel of the hand): power grip
PALM_AZ = R(22)         # palms face across the rope, turned this much toward forward

def _hand_axes(side):
    h = (HEAD[S(side, "Mid1")] - HEAD[S(side, "Hand")]).normalized()
    ac = (HEAD[S(side, "Index1")] - HEAD[S(side, "Pinky1")]).normalized()   # pinky -> index
    ac = (ac - ac.dot(h) * h).normalized()
    n = HAND[side]["n"]; n = (n - n.dot(h) * h - n.dot(ac) * ac).normalized()
    return h, ac, n
GLOC = {}; HAND_DQ = {}
for _side, _sgn in SIDES:
    h, ac, n = _hand_axes(_side)
    GLOC[_side] = h * GRIP_H + n * GRIP_N                                  # rope point, relative to the Hand head (rest)
    rd = (ac * math.cos(BETA) + h * math.sin(BETA)).normalized()           # rope direction through the fist, toward the index side
    nw = Vector((_sgn * -1.0 * math.cos(PALM_AZ), -math.sin(PALM_AZ), 0)).normalized()   # right hand palm faces +X (toward the rope), left faces -X
    Ml = Matrix((rd, n, rd.cross(n))).transposed(); Mw = Matrix((Vector((0, 0, 1)), nw, Vector((0, 0, 1)).cross(nw))).transposed()
    HAND_DQ[_side] = (Mw @ Ml.transposed()).to_quaternion()

import os as _os
GEO = {"XR": float(_os.environ.get("CSA_XR", "-0.04")), "YR": 0.0, "ZG": 2.0}
def rope_pt(side):
    return Vector((GEO["XR"], GEO["YR"], GEO["ZG"] + (HAND_SEP / 2 if side == "Right" else -HAND_SEP / 2)))
def wrist_tgt(side):
    return rope_pt(side) - HAND_DQ[side] @ GLOC[side]

def grip_arm(side, w=1.0, curl=1.15, shrug=R(36), pole=None, **kw):
    sgn = 1 if side == "Left" else -1
    d = armp(R(60), R(150), R(30), ik=wrist_tgt(side), ikw=1.0, pole=pole or (sgn * 1.0, -0.35, -0.15), hand_D=HAND_DQ[side], hand_w=w,
             curl=curl, thumb=0.9, thumb_wrap=0.0, shrug=shrug, grip=1.0, open=0.5)
    d.update(kw); return d

PHI0 = R(-5)              # hang: body leans back (feet slightly forward) so the face sits behind the rope
HANG_BODY = {"spine": (0, R(-3), 0), "chest": (0, R(-2), 0), "head": (0, R(-10), 0), "head_rel": 0.35}
def hang_legs(flex=0.0, spread=0.0):
    out = {}
    for side, sgn in SIDES:
        out[side] = {"ankle": Vector((0, 0, 0.3)), "ankle_rel": Vector((sgn * (0.055 + spread), 0.05 + 0.10 * flex, -0.872 + 0.05 * flex)),
                     "relw": 1.0, "pitch": R(38), "toe_flat": False, "knee_out": 0.04, "toe_rel": R(8)}
    return out
BASE = {"hip_off": Vector((0, 0, 0))}     # hang hips offset (solved: hips at standing height, COM under the grip)

def about_grip(phi, local):
    """Body spec rotated about the grip point G by phi (about the lateral axis; - = feet forward)."""
    G = Vector((GEO["XR"], GEO["YR"], GEO["ZG"]))
    H0 = HEAD[HIP] + BASE["hip_off"]
    s = lerp_spec(local, local, 0.0)
    q = qx(phi)
    s["hips_q"] = q @ Quaternion(local.get("hips_q") or Quaternion())
    s["hips_off"] = tuple(G + q @ (H0 + Vector(local.get("hip_shift", (0, 0, 0))) - G) - HEAD[HIP])
    return s

def hang_local(p=0.0, amp=1.0):
    s2 = math.sin(2 * math.pi * p); c2 = math.cos(2 * math.pi * p)
    sl = math.sin(2 * math.pi * p - 0.8)
    sp = dict(HANG_BODY)
    sp["spine"] = (R(1.0) * c2 * amp, R(-3) + R(1.2) * s2 * amp, 0)
    sp["chest"] = (R(-1.0) * c2 * amp, R(-2) + R(0.8) * sl * amp, 0)
    sp["head"] = (R(3) * math.sin(2 * math.pi * p + 0.6) * amp, R(-10) + R(2) * sl * amp, 0)
    sp["legs"] = hang_legs(flex=0.25 + 0.25 * sl * amp)
    sp["arms"] = {"Left": grip_arm("Left"), "Right": grip_arm("Right")}
    return sp

def hang_spec(p, amp=1.0):
    return about_grip(PHI0 + R(2.5) * math.sin(2 * math.pi * p) * amp, hang_local(p, amp))

# ---- swing lean poses (same hands, body rotated about G; one micro-cycle per clip, in phase with the hang sway) ----
SW_FWD, SW_BACK = R(-10), R(24)
def swing_spec(kind, p):
    s2 = math.sin(2 * math.pi * p); sl = math.sin(2 * math.pi * p - 0.8)
    sp = hang_local(p, 0.0)
    if kind == "Forward":     # legs lead forward and up, body arches back
        sp["spine"] = (0, R(-12) + R(0.8) * s2, 0); sp["chest"] = (0, R(-9), 0); sp["head"] = (0, R(-2) + R(1.5) * sl, 0); sp["head_rel"] = 0.5
        for side, sgn in SIDES:
            sp["legs"][side].update(ankle_rel=Vector((sgn * 0.06, -0.40 - 0.01 * sl, -0.76)), pitch=R(48), toe_rel=R(10))
        sp["hip_shift"] = (0, 0, SWING_LIFT["Forward"])
        return about_grip(PHI0 + SW_FWD + R(0.8) * s2, sp)
    # back swing: legs trail behind with bent knees, body piked forward toward the rope (chest folds in)
    sp["spine"] = (0, R(14) + R(0.8) * s2, 0); sp["chest"] = (0, R(10), 0); sp["head"] = (0, R(-10) + R(1.5) * sl, 0); sp["head_rel"] = 0.3
    for side, sgn in SIDES:
        sp["legs"][side].update(ankle_rel=Vector((sgn * 0.065, 0.36 + 0.01 * sl, -0.66)), pitch=R(42), toe_rel=R(6))
    sp["hip_shift"] = (0, 0, SWING_LIFT["Back"])
    return about_grip(PHI0 + SW_BACK + R(0.8) * s2, sp)
SWING_LIFT = {"Forward": 0.0, "Back": 0.0}
def solve_swing_lift():
    """Raise the body along its own axis until both arms stay inside 97.5% reach on every frame."""
    out = {}
    for kind in ("Forward", "Back"):
        SWING_LIFT[kind] = 0.0
        for it in range(40):
            worst = 0.0
            for f in range(0, 30, 3):
                sp = swing_spec(kind, f / 30.0); _, D, P = solve(sp)
                for side in ("Left", "Right"):
                    worst = max(worst, (wrist_tgt(side) - P[S(side, "Upperarm")]).length / (LA1 + LA2))
            if worst <= 0.975: break
            SWING_LIFT[kind] += 0.005
        out[kind] = (round(SWING_LIFT[kind], 3), round(worst, 4))
    return out

# ---- airborne poses (in place: hips at the hang location, body not rotated about G) ----
def air_spec(arms, legs, spine=(0, R(6), 0), chest=(0, R(4), 0), head=(0, R(-12), 0), lean=0.0, hip_shift=(0, 0, 0)):
    loc = {"spine": spine, "chest": chest, "head": head, "head_rel": 0.4, "arms": arms, "legs": legs, "hip_shift": hip_shift,
           "hips_q": qx(lean)}
    return about_grip(0.0, loc)

def air_legs(lf, rf):   # (y, z, pitch) hip-relative ankle per leg: y<0 forward
    return {"Left": {"ankle": Vector((0, 0, 0.3)), "ankle_rel": Vector((0.085, lf[0], lf[1])), "relw": 1.0, "pitch": lf[2], "toe_flat": False, "knee_out": 0.10},
            "Right": {"ankle": Vector((0, 0, 0.3)), "ankle_rel": Vector((-0.085, rf[0], rf[1])), "relw": 1.0, "pitch": rf[2], "toe_flat": False, "knee_out": 0.10}}

def reach_arm(side, tgt, curl=0.15, w=0.0, pole=None, shrug=R(14)):
    sgn = 1 if side == "Left" else -1
    return armp(R(60), R(150), R(20), ik=Vector(tgt), ikw=1.0, pole=pole or (sgn * 1.0, -0.2, -0.3), hand_D=HAND_DQ[side], hand_w=w,
                curl=curl, thumb=0.3, thumb_wrap=0.0, shrug=shrug, grip=0.0, open=0.75)

def G(): return Vector((GEO["XR"], GEO["YR"], GEO["ZG"]))

def grab_keys():
    g = G(); E = hang_spec(0.0)
    # f0: airborne (Fall/Leap-like): arms raised forward-up, legs apart (left forward bent, right trailing)
    f0 = air_spec({"Left": reach_arm("Left", g + Vector((0.27, -0.36, -0.30)), curl=0.25, pole=(1, 0.1, -0.6)), "Right": reach_arm("Right", g + Vector((-0.25, -0.36, -0.26)), curl=0.25, pole=(-1, 0.1, -0.6))},
                  air_legs((-0.22, -0.70, R(30)), (0.25, -0.74, R(40))), lean=R(6))
    f3 = air_spec({"Left": reach_arm("Left", wrist_tgt("Left") + Vector((0.05, -0.10, -0.05)), curl=0.1, w=0.5),
                   "Right": reach_arm("Right", wrist_tgt("Right") + Vector((-0.04, -0.09, 0.0)), curl=0.1, w=0.6)},
                  air_legs((-0.18, -0.76, R(34)), (0.18, -0.78, R(40))), spine=(0, R(0), 0), chest=(0, R(-2), 0), head=(0, R(-20), 0), lean=R(-2))
    f6 = about_grip(PHI0 * 0.6, dict(hang_local(0.0), legs=air_legs((-0.04, -0.84, R(36)), (0.08, -0.84, R(38))),
                                      arms={"Left": grip_arm("Left", curl=0.95), "Right": grip_arm("Right", curl=1.05)}))
    return [(0, f0), (3, f3), (6, f6), (9, E)]

# ---- RopeReachAir: airborne Tarzan reach (loop): upright, slight forward lean, arms out wide and forward/up, open hands, legs tucked a little ----
REACH_LEAN = R(5)
def reach_spec(p, amp=1.0):
    g = G(); s1 = math.sin(2 * math.pi * p) * amp; c1 = math.cos(2 * math.pi * p) * amp
    arms = {"Left": reach_arm("Left", g + Vector((0.44, -0.24 + 0.015 * s1, -0.34 + 0.02 * c1)), curl=0.2, pole=(1, 0.15, -0.6)),
            "Right": reach_arm("Right", g + Vector((-0.44, -0.24 - 0.015 * s1, -0.32 + 0.02 * c1)), curl=0.2, pole=(-1, 0.15, -0.6))}
    for sd in arms.values(): sd["open"] = 0.85
    legs = air_legs((-0.10 - 0.03 * s1, -0.74, R(34)), (0.08 + 0.03 * s1, -0.72, R(40)))
    return air_spec(arms, legs, spine=(0, R(4), 0), chest=(0, R(2) + R(1) * c1, 0), head=(0, R(-14), 0), lean=REACH_LEAN)

def catch_keys():
    E = hang_spec(0.0)
    f0 = reach_spec(0.0)
    # right arm leads up to the rope and closes, left arm still out
    f3 = air_spec({"Right": grip_arm("Right", grip=0.6), "Left": reach_arm("Left", wrist_tgt("Left") + Vector((0.20, -0.10, -0.20)), curl=0.15, w=0.4)},
                  air_legs((-0.06, -0.78, R(36)), (0.12, -0.76, R(40))), lean=R(-2), head=(R(-4), R(-20), 0))
    f6 = about_grip(PHI0 * 0.7, dict(hang_local(0.0), legs=air_legs((-0.02, -0.84, R(36)), (0.07, -0.84, R(38))),
                                      arms={"Left": grip_arm("Left", grip=0.8), "Right": grip_arm("Right")}))
    return [(0, f0), (3, f3), (6, f6), (9, E)]

# ---- RopeRelease: backflip dismount (in place; the hips rotate the body about its centre of mass, which never moves) ----
REL_N = 20
FLIP_TH = None
def flip_theta():
    return [(0, PHI0), (2, PHI0 - R(14)), (5, R(-95)), (9, R(-212)), (13, R(-305)), (16, R(-342)), (REL_N, REACH_LEAN - 2 * math.pi)]
TUCKL = {"Left": (0.09, -0.20, -0.30), "Right": (-0.09, -0.20, -0.30)}
def tuck_legs(w):
    out = {}
    for side, sgn in SIDES:
        out[side] = {"ankle": Vector((0, 0, 0.3)), "ankle_rel": Vector(TUCKL[side]).lerp(Vector((sgn * 0.06, 0.06, -0.85)), 1 - w), "relw": 1.0,
                     "pitch": R(40), "toe_flat": False, "knee_out": 0.10}
    return out
def tuck_arm(side, abd=R(22), swing=R(58), elbow=R(98)):
    return armp(abd, swing, elbow, ikw=0.0, hand_w=0.0, curl=0.6, thumb=0.4, grip=0.0, open=0.15)
def release_keys():
    S0 = hang_spec(0.0)
    f2 = dict(hang_local(0.0), legs=tuck_legs(0.35), arms={"Left": grip_arm("Left", grip=0.3, w=0.7), "Right": grip_arm("Right", grip=0.3, w=0.7)})
    f2["spine"] = (0, R(-8), 0); f2["head"] = (0, R(-24), 0)
    f5 = {"spine": (0, R(18), 0), "chest": (0, R(14), 0), "head": (0, R(10), 0), "head_rel": 1.0, "legs": tuck_legs(1.0),
          "arms": {"Left": tuck_arm("Left"), "Right": tuck_arm("Right")}}
    f12 = {"spine": (0, R(24), 0), "chest": (0, R(18), 0), "head": (0, R(16), 0), "head_rel": 1.0, "legs": tuck_legs(1.0),
           "arms": {"Left": tuck_arm("Left", elbow=R(104)), "Right": tuck_arm("Right", elbow=R(104))}}
    f16 = {"spine": (0, R(8), 0), "chest": (0, R(4), 0), "head": (0, R(-6), 0), "head_rel": 0.7, "legs": tuck_legs(0.45),
           "arms": {"Left": armp(R(62), R(60), R(30), ikw=0.0, hand_w=0.0, curl=0.3, grip=0.0, open=0.7), "Right": armp(R(62), R(60), R(30), ikw=0.0, hand_w=0.0, curl=0.3, grip=0.0, open=0.7)}}
    E = reach_spec(0.0)
    return [(0, S0), (2, f2), (5, f5), (12, f12), (16, f16), (REL_N, E)]
REL = {"corr": {}, "com0": None, "com1": None}
def release_spec(f):
    s = dict(keyed(KEYS["release"], f))
    if 0 < f < REL_N:
        s["hips_q"] = qx(keyed_val(flip_theta(), f))
        base = Vector(s.get("hips_off", (0, 0, 0)))
        s["hips_off"] = tuple(base + Vector(REL["corr"].get(f, (0, 0, 0))))
    return s
def build_release():
    """COM path = straight blend between the hang COM and the ReachAir COM (in place); the hips carry the flip rotation."""
    REL["corr"] = {}
    c0 = com_of(release_spec(0)); c1 = com_of(release_spec(REL_N)); REL["com0"], REL["com1"] = c0, c1
    for f in range(1, REL_N):
        tgt = c0.lerp(c1, smooth(f / REL_N)); corr = Vector()
        for it in range(8):
            REL["corr"][f] = tuple(corr); com = com_of(release_spec(f)); d = tgt - com
            if d.length < 2e-4: break
            corr += d
        REL["corr"][f] = tuple(corr)
    return {"com_start": [round(x, 3) for x in c0], "com_end": [round(x, 3) for x in c1]}

# ---- rope grip: fingers and thumb wrap the rope (geometric, per joint), open hands otherwise ----
FINGER_T = 0.0105     # finger half-thickness (measured on the hand mesh ~ 8-9 mm)
THUMB_T = 0.0110
def _signed(a, b, ax):
    a = (a - a.dot(ax) * ax); b = (b - b.dot(ax) * ax)
    if a.length < 1e-8 or b.length < 1e-8: return 0.0
    a.normalize(); b.normalize(); return math.atan2(a.cross(b).dot(ax), a.dot(b))
def _seg(side, fn, i):
    b = S(side, "%s%d" % (fn, i))
    return b, ((TAIL[b] - HEAD[b]) if i == 3 else (HEAD[S(side, "%s%d" % (fn, i + 1))] - HEAD[b]))
REST_CURL = {}
for _side, _sgn in SIDES:
    for fn in FINGERS + ("Thumb",):
        for i in (1, 2, 3):
            b, sg = _seg(_side, fn, i)
            pdir = (HEAD[S(_side, "Mid1")] - HEAD[S(_side, "Hand")]) if i == 1 else _seg(_side, fn, i - 1)[1]
            REST_CURL[b] = _signed(pdir, sg, HAND[_side]["curl"])
def _line_d(p, C):
    return math.hypot(p.x - C.x, p.y - C.y)
def finger_hook(spec, D, P):
    for side, sgn in SIDES:
        a = spec["arms"][side]
        if "open" not in a and "grip" not in a: continue      # arm did not ask for explicit fingers: keep the solver's curl
        gw = max(0.0, min(1.0, a.get("grip", 0.0))); op = a.get("open", 0.6)
        hd = S(side, "Hand"); C = rope_pt(side)
        for fn in FINGERS + ("Thumb",):
            if fn == "Thumb": _thumb(side, a, gw, op, D, P, C); continue
            for i in (1, 2, 3):
                b, sg = _seg(side, fn, i); par = PARENT[b]
                P[b] = P[par] + D[par] @ (HEAD[b] - HEAD[par])
                base = D[par]
                if fn == "Thumb" and i == 1:          # opposition: swing the thumb around the rope (about the hand's long axis)
                    ax = D[hd] @ HAND[side]["h"]
                    e0 = _line_d(P[b] + (qa(ax, R(30)) @ base) @ sg, C); e1 = _line_d(P[b] + (qa(ax, R(-30)) @ base) @ sg, C)
                    if e1 < e0: ax = -ax
                    a_open = -0.3 * op
                elif fn == "Thumb":                  # flexion: close over the fingers
                    v = base @ sg; to = Vector((C.x - P[b].x, C.y - P[b].y, 0))
                    ax = v.cross(to); ax = ax.normalized() if ax.length > 1e-6 else (D[hd] @ HAND[side]["curl"])
                    a_open = -0.3 * op
                else:
                    ax = D[hd] @ HAND[side]["curl"]
                    a_open = -REST_CURL[b] * op
                tgt = ROPE_R + (THUMB_T if fn == "Thumb" else FINGER_T)
                a_fin = a_open
                if gw > 1e-6:
                    def endd(ang): return _line_d(P[b] + (qa(ax, ang) @ base) @ sg, C)
                    lo_a = a_open - R(30)
                    if endd(a_open) <= tgt:                 # already touching: open until it just clears
                        ang = a_open
                        while ang > lo_a and endd(ang) < tgt: ang -= R(1)
                        a_wrap = ang
                    else:
                        best = (9e9, a_open); ang = a_open; a_wrap = None
                        while ang < R(125):
                            dd = endd(ang)
                            if dd < best[0]: best = (dd, ang)
                            if dd <= tgt: a_wrap = ang; break
                            ang += R(1)
                        a_wrap = a_wrap if a_wrap is not None else best[1]
                    a_fin = lerp(a_open, a_wrap, gw)
                D[b] = qa(ax, a_fin) @ base
def _thumb(side, a, gw, op, D, P, C):
    """Open: slight extension about the curl axis. Grip: CCD the thumb tip onto the outside of the index finger's middle phalanx (thumb closes over the fingers)."""
    hd = S(side, "Hand"); ch = [S(side, "Thumb%d" % i) for i in (1, 2, 3)]
    ax = D[hd] @ HAND[side]["curl"]
    for i, b in enumerate(ch):
        par = PARENT[b]; P[b] = P[par] + D[par] @ (HEAD[b] - HEAD[par])
        D[b] = qa(ax, -0.25 * op) @ D[par]
    if gw <= 1e-6: return
    Dopen = {b: D[b].copy() for b in ch}
    i2 = S(side, "Index2"); mid = P[i2] + D[i2] @ ((HEAD[S(side, "Index3")] - HEAD[i2]) * 0.6)
    radial = Vector((mid.x - C.x, mid.y - C.y, 0)).normalized()
    tgt = mid + radial * (FINGER_T + THUMB_T + 0.006) + Vector((0, 0, 0.008))
    Dc = dict(Dopen)
    def fkpos():
        p1 = P[ch[0]]; p2 = p1 + Dc[ch[0]] @ (HEAD[ch[1]] - HEAD[ch[0]]); p3 = p2 + Dc[ch[1]] @ (HEAD[ch[2]] - HEAD[ch[1]])
        return [p1, p2, p3], p3 + Dc[ch[2]] @ (TAIL[ch[2]] - HEAD[ch[2]])
    for it in range(20):
        for j in (2, 1, 0):
            pts, tip = fkpos()
            q = (tip - pts[j]).rotation_difference(tgt - pts[j]); q = Quaternion().slerp(q, 0.6)
            for k in range(j, 3): Dc[ch[k]] = q @ Dc[ch[k]]
    for b in ch: D[b] = slerp(Dopen[b], Dc[b], gw)
    pts, tip = fkpos()
    a["_thumb_err"] = (tip - tgt).length

K.POST_ARMS = finger_hook

KEYS = {}
CLIPS_R = {
    "RopeGrab": dict(frames=9, loop=False, fn=lambda f, n: keyed(KEYS["grab"], f)),
    "RopeHang": dict(frames=60, loop=True, fn=lambda f, n: hang_spec(f / n)),
    "RopeSwingForward": dict(frames=30, loop=True, fn=lambda f, n: swing_spec("Forward", f / n)),
    "RopeSwingBack": dict(frames=30, loop=True, fn=lambda f, n: swing_spec("Back", f / n)),
    "RopeRelease": dict(frames=REL_N, loop=False, fn=lambda f, n: release_spec(f)),
    "RopeReachAir": dict(frames=30, loop=True, fn=lambda f, n: reach_spec(f / n)),
    "RopeCatch": dict(frames=9, loop=False, fn=lambda f, n: keyed(KEYS["catch"], f)),
}

def solve_base():
    """Hips at standing height; grip height so the top arm is ~93% extended; rope line through the COM's horizontal position."""
    BASE["hip_off"] = Vector((0, 0, 0))
    for it in range(6):
        # COM of the hang pose, horizontal
        com = com_of(hang_spec(0.0, amp=0.0))
        GEO["YR"] += 0.0 if it == 0 and False else 0.0
        # rotate so the COM sits under G: shift the rope line instead of the hips (hips stay at the origin)
        G0 = Vector((0, GEO["YR"], GEO["ZG"]))
        GEO["YR"] = com.y if it == 0 else GEO["YR"] + (com.y - GEO["YR"])
        # grip height from the top-arm extension
        sp = hang_spec(0.0, amp=0.0); _, D, P = solve(sp)
        sh = P[S("Right", "Upperarm")]; dist = (wrist_tgt("Right") - sh).length
        GEO["ZG"] += (0.975 * (LA1 + LA2) - dist)
    return {"YR": GEO["YR"], "ZG": GEO["ZG"], "com_y": com.y, "top_arm_ext": dist / (LA1 + LA2)}

def build_action_r(name):
    clip = CLIPS_R[name]; n = clip["frames"]; aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = 0.0
    for f in range(0, n + 1):
        ff = 0 if (clip["loop"] and f == n) else f
        spec = clip["fn"](ff, n)
        pose, _, _ = solve(spec)
        over = max([over] + [v for k, v in spec["_over"].items() if k.endswith("Arm")])
        for bn, (q, loc) in pose.items():
            pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
            if bn in prev and prev[bn].dot(q) < 0: q = -q
            prev[bn] = q
            pb.rotation_quaternion = q
            pb.keyframe_insert("rotation_quaternion", frame=f, group=bn)
            if bn == HIP:
                pb.location = loc; pb.keyframe_insert("location", frame=f, group=bn)
            else:
                pb.location = (0, 0, 0)
    for fc in act.fcurves:
        for k in fc.keyframe_points: k.interpolation = "LINEAR"
    act.frame_range = (0, n); act.use_frame_range = True
    try: act.use_cyclic = clip["loop"]
    except Exception: pass
    act["jam019_loop"] = int(clip["loop"]); act["jam019_frames"] = n
    act["jam022_grip_blender"] = [GEO["XR"], GEO["YR"], GEO["ZG"]]
    return act, over

def rope_guide():
    ob = bpy.data.objects.get("CSA_RopeGuide")
    if ob: bpy.data.objects.remove(ob, do_unlink=True)
    me = bpy.data.meshes.get("CSA_RopeGuide")
    if me: bpy.data.meshes.remove(me)
    import bmesh
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=16, radius1=ROPE_R, radius2=ROPE_R, depth=2.6)
    me = bpy.data.meshes.new("CSA_RopeGuide"); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("CSA_RopeGuide", me); bpy.context.scene.collection.objects.link(ob)
    ob.location = (GEO["XR"], GEO["YR"], GEO["ZG"] + 0.2); ob.color = (0.55, 0.38, 0.16, 1)
    ob["jam022"] = "review guide only: 5 cm rope on the grip line; not exported"
    return ob

if __name__ == "__main__" or True:
    REP = {"base": solve_base()}
    KEYS["grab"] = grab_keys(); KEYS["release"] = release_keys(); KEYS["catch"] = catch_keys()
    REP["swing_lift"] = solve_swing_lift()
    REP["release_com"] = build_release()
    names = [a for a in ARGS if not a.startswith("-")] or list(CLIPS_R)
    for nm in names:
        act, over = build_action_r(nm)
        REP[nm] = {"frames": CLIPS_R[nm]["frames"], "loop": CLIPS_R[nm]["loop"], "max_arm_overreach_m": round(over, 4)}
    rope_guide()
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    REP["grip_blender"] = [round(GEO["XR"], 4), round(GEO["YR"], 4), round(GEO["ZG"], 4)]
    REP["grip_unity"] = [round(-GEO["XR"], 4), round(GEO["ZG"], 4), round(-GEO["YR"], 4)]
    if "--nosave" not in ARGS:
        bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REP, default=str))
