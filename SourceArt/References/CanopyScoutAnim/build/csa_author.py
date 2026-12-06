# JAM-019 Batch 1: Canopy Scout Idle, Walk, WalkSlow, Run (in place, looping) and an over-the-shoulder Roll (root motion 2.0 m).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_author.py
# Contract = the Adventurer clips (30 fps; Idle 90 f, Walk 24 f @ 4.0 m/s, WalkSlow 33 f @ 1.333 m/s, Run 22 f @ 7.0 m/s,
# Roll 24 f with 2.0 m forward root travel, ending in the Idle pose). Original keyframed work by the modeller agent.
import bpy, sys, os, math, json, importlib
import numpy as np
sys.path.append(os.path.dirname(os.path.abspath(__file__)) if "__file__" in dir() else "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build")
sys.path.append("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build")
import csa_solver as K
importlib.reload(K)
from csa_solver import *
from mathutils import Vector, Quaternion

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = [a for a in ARGS if not a.startswith("-")]
mesh = bpy.data.objects["CSA_ScoutMesh"]
vl = bpy.context.view_layer
REPORT = {}

def armp(abd, swing, elbow, **kw):
    d = {"abd": abd, "swing": swing, "elbow": elbow}; d.update(kw); return d

DEF = {"ikw": 0.0, "relw": 0.0, "shrug": 0.0, "sfwd": 0.0, "wrist": 0.0, "wrist_roll": 0.0, "knee_out": 0.12, "twist": 0.0, "pron": 0.0,
       "curl": 0.35, "thumb": 0.3, "pole_z": 0.0, "yaw": 0.0, "toe_rel": 0.0, "toe_flat": True, "head_rel": 0.0, "pitch": 0.0,
       "hips_off": (0, 0, 0), "hips_rot": (0, 0, 0), "spine": (0, 0, 0), "chest": (0, 0, 0), "head": (0, 0, 0)}

def lerp_spec(a, b, t):
    def L(x, y):
        if x is None: return y
        if y is None: return x
        if isinstance(x, Quaternion) or isinstance(y, Quaternion): return slerp(Quaternion(x), Quaternion(y), t)
        if isinstance(x, dict):
            keys = [k2 for k2 in list(x) + [k3 for k3 in y if k3 not in x] if not k2.startswith("_")]
            return {k2: L(x.get(k2, DEF.get(k2)), y.get(k2, DEF.get(k2))) for k2 in keys}
        if isinstance(x, bool): return x if t < 0.5 else y
        if isinstance(x, Vector) or isinstance(y, Vector): return Vector(x).lerp(Vector(y), t)
        if isinstance(x, (tuple, list)): return tuple(lerp(xi, yi, t) for xi, yi in zip(x, y))
        return lerp(x, y, t)
    return L(a, b)

def keyed(keys, f):
    if f >= keys[-1][0]: return keys[-1][1]
    for (f0, s0), (f1, s1) in zip(keys, keys[1:]):
        if f0 <= f < f1:
            return lerp_spec(s0, s1, smooth((f - f0) / (f1 - f0)))
    return keys[0][1]

def keyed_val(pts, f):
    """Piecewise cubic Hermite (Catmull-Rom tangents, flat ends)."""
    xs = [p[0] for p in pts]; ys = [p[1] for p in pts]
    if f <= xs[0]: return ys[0]
    if f >= xs[-1]: return ys[-1]
    for i in range(len(xs) - 1):
        if xs[i] <= f <= xs[i + 1]:
            h = xs[i + 1] - xs[i]; t = (f - xs[i]) / h
            m0 = (ys[i + 1] - ys[i - 1]) / (xs[i + 1] - xs[i - 1]) if i > 0 else 0.0
            m1 = (ys[i + 2] - ys[i]) / (xs[i + 2] - xs[i]) if i + 2 < len(xs) else 0.0
            h00 = 2*t**3 - 3*t**2 + 1; h10 = t**3 - 2*t**2 + t; h01 = -2*t**3 + 3*t**2; h11 = t**3 - t**2
            return h00 * ys[i] + h10 * h * m0 + h01 * ys[i + 1] + h11 * h * m1

def shift(spec, off):
    s = lerp_spec(spec, spec, 0.0)
    s["hips_off"] = tuple(Vector(s["hips_off"]) + Vector(off))
    for side in ("Left", "Right"):
        s["legs"][side]["ankle"] = Vector(s["legs"][side]["ankle"]) + Vector(off)
    return s

def planted(x, y=0.0, pitch=0.0, z=0.0, yaw=0.0):
    return {"ankle": ankle_from_contact(x, y, pitch, z), "pitch": pitch, "yaw": yaw}

# ---------------- Idle (relaxed: soft elbows, loose wrists, curled fingers, weight shift) ----------------
IDLE_X = 0.10
def idle_spec(p):
    s = math.sin(2 * math.pi * p)
    br = math.sin(2 * math.pi * 3 * p)
    brl = math.sin(2 * math.pi * 3 * p - 0.9)
    return {
        "hips_off": (0.018 * s, 0.0, -0.022 + 0.004 * br),
        "hips_rot": (R(2.0) * s, R(1.5), R(-2.5) * s),
        "spine": (R(-1.0) * s, R(1.0) + R(0.8) * br, R(1.5) * s),
        "chest": (0, R(-1.5) * br, R(1.0) * s),
        "head": (R(4.0) * math.sin(2 * math.pi * p + 1.0), R(-1.0), 0),
        "arms": {"Left": armp(R(13) + R(1.0) * brl, R(4) + R(1.5) * s, R(20) + R(2) * brl, shrug=R(1.0) * br, sfwd=R(2), wrist=R(8) + R(2) * brl, twist=R(10), curl=0.45),
                 "Right": armp(R(20) + R(1.0) * brl, R(4) - R(1.5) * s, R(24) + R(2) * brl, shrug=R(1.0) * br, sfwd=R(2), wrist=R(10) + R(2) * brl, twist=R(10), curl=0.5)},
        "legs": {"Left": planted(IDLE_X, 0.0, 0.0, yaw=R(7)),
                 "Right": planted(-IDLE_X, 0.02, 0.0, yaw=R(-7))},
    }

# ---------------- Walk / Run (in place; stance foot moves back at exactly v) ----------------
WS_FRAMES, WS_DUTY, WS_SWEEP = 33, 0.60, 0.88
TUNE = {}   # kind -> (hz, y_center) chosen by tune_loco
def loco_cfg(kind):
    if kind == "WalkSlow":
        T = WS_FRAMES / FPS
        c = dict(v=WS_SWEEP / (T * WS_DUTY), frames=WS_FRAMES, duty=WS_DUTY, bob=0.018, bob_sign=1.0,
                 sway=0.022, hz=-0.04, yc=0.02, lean=R(3), yaw=R(6), x=0.085, lift=0.07, kick=0.03, heel=R(18), toeoff=R(30),
                 abd=R(12), arm=R(13), arm_bias=R(3), elbow=R(18), elbow_fwd=R(12), wrist=R(8), lag=0.07)
    elif kind == "Walk":
        c = dict(v=4.0, frames=24, duty=0.27, bob=0.035, hz=-0.06, yc=0.05, lean=R(7), yaw=R(9),
                 x=0.08, lift=0.16, kick=0.12, heel=R(14), toeoff=R(38),
                 abd=R(13), arm=R(20), arm_bias=R(6), elbow=R(32), elbow_fwd=R(22), wrist=R(12), lag=0.06)
    else:
        c = dict(v=7.0, frames=22, duty=0.18, bob=0.05, hz=-0.08, yc=0.06, lean=R(13), yaw=R(11),
                 x=0.07, lift=0.26, kick=0.30, heel=R(8), toeoff=R(45),
                 abd=R(14), arm=R(36), arm_bias=R(8), elbow=R(62), elbow_fwd=R(28), wrist=R(14), lag=0.05)
    if kind in TUNE: c["hz"], c["yc"] = TUNE[kind]
    T = c["frames"] / FPS; c["sweep"] = c["v"] * T * c["duty"]; c["y_front"] = c["yc"] - c["sweep"] / 2
    return c

def foot_cycle(cfg, p):
    T = cfg["frames"] / FPS; d = cfg["duty"]; v = cfg["v"]
    sweep = cfg["sweep"]
    yf = cfg["y_front"]; yb = yf + sweep
    def stance_state(s):
        y = yf + sweep * s
        if s < 0.25: pitch = -cfg["heel"] * (1 - smooth(s / 0.25))
        elif s < 0.55: pitch = 0.0
        else: pitch = cfg["toeoff"] * smooth((s - 0.55) / 0.45)
        return y, pitch
    p = p % 1.0
    if p < d:
        y, pitch = stance_state(p / d)
        return ankle_from_contact(0, y, pitch), pitch, True
    s = (p - d) / (1 - d)
    A0 = ankle_from_contact(0, yb, cfg["toeoff"]); A1 = ankle_from_contact(0, yf, -cfg["heel"])
    sw_len = (1 - d) * T
    m0 = v * sw_len * 0.6; m1 = v * sw_len * 0.25
    h00 = 2*s**3 - 3*s**2 + 1; h10 = s**3 - 2*s**2 + s; h01 = -2*s**3 + 3*s**2; h11 = s**3 - s**2
    y = h00 * A0.y + h10 * m0 + h01 * A1.y + h11 * m1
    y += cfg["kick"] * math.sin(math.pi * s) * (1 - s) * 1.6
    se = s ** 0.8
    z = lerp(A0.z, A1.z, s) + cfg["lift"] * math.sin(math.pi * se)
    pitch = lerp(cfg["toeoff"], -cfg["heel"], smooth(s)) + R(15) * math.sin(math.pi * s)
    return Vector((0, y, z)), pitch, False

def loco_arm(cfg, side_sign, th, extra_abd=0.0):
    sw = side_sign * cfg["arm"] * math.cos(th) + cfg["arm_bias"]
    fwd = max(0.0, (sw - cfg["arm_bias"]) / cfg["arm"])
    vel = -side_sign * math.sin(th)
    return armp(cfg["abd"] + extra_abd + R(3) * fwd, sw, cfg["elbow"] + cfg["elbow_fwd"] * fwd,
               sfwd=0.18 * (sw - cfg["arm_bias"]), wrist=R(5) + cfg["wrist"] * vel * 0.6,
               twist=R(8), shrug=R(1.5) * fwd, curl=0.5 if cfg["v"] < 5 else 0.75)

def loco_spec(kind, p):
    cfg = loco_cfg(kind); d = cfg["duty"]
    legs = {}
    for side, sgn, ph in (("Left", 1, 0.0), ("Right", -1, 0.5)):
        A, pitch, st = foot_cycle(cfg, p + ph)
        A.x = sgn * cfg["x"]
        legs[side] = {"ankle": A, "pitch": pitch, "toe_rel": 0.0, "knee_out": 0.08, "stance": st}
    c = math.cos(2 * math.pi * p)
    bob = cfg.get("bob_sign", -1.0) * cfg["bob"] * math.cos(4 * math.pi * (p - d / 2))
    sway = cfg.get("sway", 0.012) * math.cos(2 * math.pi * (p - d / 2))
    yaw = cfg["yaw"] * c
    th = 2 * math.pi * (p - cfg["lag"])
    return {
        "hips_off": (sway, 0.0, cfg["hz"] + bob),
        "hips_rot": (-yaw, cfg["lean"] * 0.4, R(3) * math.cos(2 * math.pi * (p - d / 2))),
        "spine": (yaw * 1.1, cfg["lean"] * 0.4 + R(2) * math.cos(4 * math.pi * (p - d / 2)), 0),
        "chest": (yaw * 0.9, cfg["lean"] * 0.3, 0),
        "head": (0, R(-2), 0),
        "arms": {"Left": loco_arm(cfg, -1, th), "Right": loco_arm(cfg, 1, th, R(8))},   # right hand clears the hip holster
        "legs": legs,
    }

def tune_loco(kind):
    """Closest to the authored hips height / stance centre at which no planted (stance) foot misses its target."""
    base = loco_cfg(kind); n = base["frames"]; best = None
    for yc100 in range(-4, 15, 1):
        for hz100 in range(-2, -19, -1):
            TUNE[kind] = (hz100 / 100.0, yc100 / 100.0)
            worst = 0.0
            for f in range(n):
                sp = loco_spec(kind, f / n); solve(sp)
                worst = max([worst] + [sp["_over"][sd + "Leg"] for sd in ("Left", "Right") if sp["legs"][sd].get("stance", True)])
            if worst < 0.0015:
                hz = min(base["hz"], hz100 / 100.0)     # never higher than authored; lower only if needed
                cost = abs(yc100 / 100.0 - base["yc"]) + 2.0 * abs(hz - base["hz"])
                if best is None or cost < best[0]: best = (cost, hz, yc100 / 100.0)
                break
    if best is None: raise RuntimeError("no reachable stance for " + kind)
    TUNE[kind] = (best[1], best[2])
    return TUNE[kind]

# ---------------- Roll: over the RIGHT shoulder, diagonally across the back to the LEFT hip ----------------
ROLL_N, ROLL_DIST = 24, 2.0 * 2.000 / 2.032   # Unity humanoid bodyPosition measured 2.032 m at 2.0 authored: scaled to read 2.000 in Unity
def roll_y(f):
    t = f / ROLL_N; return -ROLL_DIST * (t + t * t - t ** 3)
ROLL_PITCH = [(0, R(0)), (3, R(32)), (6, R(95)), (9, R(168)), (12, R(228)), (15, R(282)), (18, R(322)), (21, R(350)), (24, R(360))]
ROLL_Z = [(0, -0.05), (3, -0.24), (6, -0.42), (9, -0.55), (12, -0.56), (15, -0.56), (18, -0.47), (21, -0.24), (24, -0.022)]
# Body orientation during contact: yaw the right shoulder forward and tilt it up, so a pitch about the world lateral axis
# draws the contact line from the right shoulder blade, diagonally across the back, to the left hip.
ROLL_PSI, ROLL_TILT = R(46), R(30)
def _diag():
    nb = Vector((math.cos(ROLL_PSI), -math.sin(ROLL_PSI), 0.0)) * math.cos(ROLL_TILT) + Vector((0, 0, math.sin(ROLL_TILT)))
    return nb.normalized().rotation_difference(Vector((1, 0, 0)))
QDIAG = _diag()
ROLL_W = [(0, 0.0), (2, 0.15), (5, 0.85), (7, 1.0), (14, 1.0), (17, 0.7), (20, 0.2), (23, 0.0), (24, 0.0)]
TUCK = {"Left": Vector((0.09, -0.17, -0.28)), "Right": Vector((-0.08, -0.15, -0.27))}
def tuck(side, relw, pitch=R(40), ankle=None):
    return {"ankle": ankle if ankle is not None else Vector((0, 0, 0.3)), "ankle_rel": TUCK[side], "relw": relw, "pitch": pitch, "toe_flat": False, "knee_out": 0.0}
IDLE0 = idle_spec(0.0)
END = {"shift": None}
def roll_keys():
    E = END["shift"]
    land_arms = {"Left": armp(R(45), R(30), R(35), shrug=R(3), wrist=R(-6), twist=R(5)), "Right": armp(R(45), R(30), R(35), shrug=R(3), wrist=R(-6), twist=R(5))}
    return [
        (0, {"spine": (0, R(6), 0), "chest": (0, R(3), 0), "head": (0, R(-6), 0), "head_rel": 0.0, "arms": land_arms,
             "legs": {"Left": dict(planted(IDLE_X, 0.0, R(-4), yaw=R(5)), ankle_rel=TUCK["Left"], relw=0.0),
                      "Right": dict(planted(-IDLE_X, 0.03, R(-4), yaw=R(-5)), ankle_rel=TUCK["Right"], relw=0.0)}}),
        # dive: reach forward and down, right arm leads diagonally, eyes to the left
        (3, {"spine": (R(-4), R(16), R(-4)), "chest": (R(-6), R(14), R(-4)), "head": (R(14), R(10), R(6)), "head_rel": 1.0,
             "arms": {"Left": armp(R(26), R(62), R(30), wrist=R(-20), curl=0.25), "Right": armp(R(32), R(66), R(22), wrist=R(-20), curl=0.25)},
             "legs": {"Left": dict(planted(IDLE_X, -0.06, R(35), yaw=R(5)), ankle_rel=TUCK["Left"], relw=0.0),
                      "Right": dict(planted(-IDLE_X, -0.03, R(42), yaw=R(-5)), ankle_rel=TUCK["Right"], relw=0.0)}}),
        # hands touch, elbows give, chin to the LEFT shoulder, legs push off and start to fold
        (6, {"spine": (R(-6), R(28), R(-6)), "chest": (R(-8), R(30), R(-6)), "head": (R(45), R(55), R(40)), "head_rel": 1.0,
             "arms": {"Left": armp(R(36), R(78), R(78), wrist=R(-35), curl=0.3), "Right": armp(R(46), R(60), R(55), wrist=R(-20), curl=0.3)},
             "legs": {"Left": tuck("Left", 0.45, R(50), ankle_from_contact(IDLE_X, -0.10, R(55))), "Right": tuck("Right", 0.55, R(50), ankle_from_contact(-IDLE_X, -0.08, R(55)))}}),
        # right shoulder blade on the floor, fully tucked
        (9, {"spine": (R(-6), R(32), R(-6)), "chest": (R(-8), R(34), R(-6)), "head": (R(45), R(58), R(40)), "head_rel": 1.0,
             "arms": {"Left": armp(R(56), R(30), R(86), curl=0.5), "Right": armp(R(60), R(28), R(84), curl=0.5)},
             "legs": {"Left": tuck("Left", 1.0), "Right": tuck("Right", 1.0)}}),
        (12, {"spine": (R(-4), R(32), R(-4)), "chest": (R(-6), R(32), R(-4)), "head": (R(36), R(42), R(28)), "head_rel": 1.0,
              "arms": {"Left": armp(R(58), R(28), R(88), curl=0.5), "Right": armp(R(60), R(26), R(88), curl=0.5)},
              "legs": {"Left": tuck("Left", 1.0), "Right": tuck("Right", 1.0)}}),
        # left hip on the floor, right foot reaches for the ground ahead
        (15, {"spine": (0, R(24), 0), "chest": (0, R(20), 0), "head": (R(14), R(26), R(10)), "head_rel": 1.0,
              "arms": {"Left": armp(R(54), R(36), R(74), curl=0.45), "Right": armp(R(50), R(40), R(72), curl=0.45)},
              "legs": {"Left": tuck("Left", 1.0, R(30)), "Right": tuck("Right", 0.85, R(20))}}),
        # right foot planted, left shin folded under, chest over the knee
        (18, {"spine": (0, R(24), 0), "chest": (0, R(16), 0), "head": (0, R(8), 0), "head_rel": 0.4,
              "arms": {"Left": armp(R(42), R(44), R(55), curl=0.4), "Right": armp(R(30), R(36), R(50), curl=0.4)},
              "legs": {"Left": tuck("Left", 0.75, R(40)), "Right": dict(planted(-IDLE_X + 0.01, E - 0.02, R(5), yaw=R(-5)), ankle_rel=TUCK["Right"], relw=0.0, knee_out=0.15)}}),
        (21, {"spine": (0, R(14), 0), "chest": (0, R(8), 0), "head": (0, R(-2), 0), "head_rel": 0.0,
              "arms": {"Left": armp(R(24), R(30), R(45), curl=0.4), "Right": armp(R(24), R(20), R(42), curl=0.4)},
              "legs": {"Left": dict(planted(IDLE_X, E + 0.0, R(10), yaw=R(5)), ankle_rel=TUCK["Left"], relw=0.0),
                       "Right": dict(planted(-IDLE_X, E + 0.02, 0.0, yaw=R(-7)), ankle_rel=TUCK["Right"], relw=0.0)}}),
        (24, shift(IDLE0, (0, E, 0))),
    ]

ROLL = {"keys": None, "corr": {}}
def roll_spec(f):
    s = dict(keyed(ROLL["keys"], f))
    th = keyed_val(ROLL_PITCH, f); w = keyed_val(ROLL_W, f)
    s["hips_q"] = qx(th) @ Quaternion().slerp(QDIAG, max(0.0, min(1.0, w)))
    cx, cy, cz = ROLL["corr"].get(f, (0.0, 0.0, 0.0))
    base_z = keyed_val(ROLL_Z, f)
    if f >= 22: base_z = lerp(keyed_val(ROLL_Z, f), IDLE0["hips_off"][2], smooth((f - 21) / 3))
    s["hips_off"] = (cx, roll_y(f) + cy, base_z + cz)
    return s

def eval_mesh_world():
    vl.update()
    dg = bpy.context.evaluated_depsgraph_get()
    eo = mesh.evaluated_get(dg); me = eo.data
    co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    M = np.array(eo.matrix_world)
    return co @ M[:3, :3].T + M[:3, 3]

_gi = {g.index: g.name for g in mesh.vertex_groups}
DOM = np.array([_gi[max(v.groups, key=lambda g: g.weight).group] if len(v.groups) else "" for v in mesh.data.vertices])

_RCO = np.empty(len(mesh.data.vertices) * 3); mesh.data.vertices.foreach_get("co", _RCO); RCO = _RCO.reshape(-1, 3)
_hc = np.array(HEAD["CC_Base_Head"]) + np.array((0, -0.01, 0.09))
HAT = np.array([("Head" in d or "Facial" in d or "Jaw" in d or "Eye" in d) for d in DOM]) & ((np.linalg.norm(RCO - _hc, axis=1) > 0.125) | (RCO[:, 2] > 1.68))
_neckish = np.array([("Head" in d or "Neck" in d or "Facial" in d) for d in DOM])
BRAID = (_neckish & (RCO[:, 1] > 0.115)) | ((np.abs(RCO[:, 0]) < 0.07) & (RCO[:, 1] > 0.165) & (RCO[:, 2] > 1.1))
HAT = HAT | BRAID   # braid and hat brim: rigidly skinned accessories, excluded from the floor solve and reported
HANDS = np.array([any(k in d for k in ("Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky")) for d in DOM])
BODY = ~(HAT | HANDS)

def com_of(spec):
    apply_pose(solve(spec)[0]); vl.update(); return com_from_pose()

def build_roll():
    """Root path = centre of mass: x held at 0, forward follows roll_y exactly; hips lifted so the mesh stays on the floor."""
    ROLL["corr"] = {}
    # end placement: the Idle pose, shifted so the COM has travelled exactly ROLL_DIST
    END["shift"] = -ROLL_DIST
    ROLL["keys"] = roll_keys()
    c0 = com_of(roll_spec(0)); ci = com_of(IDLE0)
    END["shift"] = -ROLL_DIST + (c0.y - ci.y)
    ROLL["keys"] = roll_keys()
    log = {}
    for f in range(ROLL_N + 1):
        cx = cy = cz = 0.0
        for it in range(8):
            ROLL["corr"][f] = (cx, cy, cz)
            sp = roll_spec(f)
            com = com_of(sp)
            P = eval_mesh_world()
            minz = float(P[BODY, 2].min())
            tx, ty = -com.x, (c0.y + roll_y(f)) - com.y
            lift = (-0.012 - minz) if 8 <= f <= 16 else (max(0.0, -0.012 - minz) if 3 <= f <= 22 else 0.0)   # hold floor contact while rolling
            if 5 <= f <= 7: lift = max(lift, -0.02 - float(P[HANDS, 2].min()))   # hands take the weight before the shoulder lands
            if abs(tx) < 2e-4 and abs(ty) < 2e-4 and abs(lift) < 2e-4: break
            cx += tx; cy += ty; cz += lift
        ROLL["corr"][f] = (cx, cy, cz)
    # smooth the floor lift a little (keeps the contact but removes frame-to-frame pops)
    zs = [ROLL["corr"][f][2] for f in range(ROLL_N + 1)]
    zsm = [max(zs[f], (zs[max(0, f - 1)] + 2 * zs[f] + zs[min(ROLL_N, f + 1)]) / 4) for f in range(ROLL_N + 1)]
    for f in range(ROLL_N + 1):
        cx, cy, _ = ROLL["corr"][f]; ROLL["corr"][f] = (cx, cy, zsm[f])
    # get-up: hips rise at a constant rate from the hip contact (f15) to the crouch on both feet (f20), no pop
    def base_z(f):
        return roll_spec(f)["hips_off"][2] - ROLL["corr"][f][2]
    z15 = base_z(15) + ROLL["corr"][15][2]; z20 = base_z(20) + ROLL["corr"][20][2]
    for f in range(16, 20):
        cx, cy, _ = ROLL["corr"][f]
        ROLL["corr"][f] = (cx, cy, lerp(z15, z20, (f - 15) / 5.0) - base_z(f))
    # re-centre the COM after the height change (x/y only)
    for f in range(16, 20):
        for it in range(4):
            cx, cy, cz = ROLL["corr"][f]; com = com_of(roll_spec(f))
            ROLL["corr"][f] = (cx - com.x, cy + (c0.y + roll_y(f)) - com.y, cz)
    return c0

CLIPS = {
    "Idle": dict(frames=90, loop=True, fn=lambda f, n: idle_spec(f / n)),
    "Walk": dict(frames=24, loop=True, fn=lambda f, n: loco_spec("Walk", f / n)),
    "WalkSlow": dict(frames=WS_FRAMES, loop=True, fn=lambda f, n: loco_spec("WalkSlow", f / n)),
    "Run": dict(frames=22, loop=True, fn=lambda f, n: loco_spec("Run", f / n)),
    "Roll": dict(frames=ROLL_N, loop=False, fn=lambda f, n: roll_spec(f)),
}

def build_action(name):
    clip = CLIPS[name]; n = clip["frames"]; aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = 0.0
    for f in range(0, n + 1):
        ff = 0 if (clip["loop"] and f == n) else f
        spec = clip["fn"](ff, n)
        pose, _, _ = solve(spec)
        over = max([over] + [spec["_over"][sd + "Leg"] for sd in ("Left", "Right") if spec["legs"][sd].get("stance", spec["legs"][sd].get("relw", 0.0) < 0.5)])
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
    return act, over

if __name__ == "__main__" or True:
    names = ONLY or list(CLIPS)
    for kind in ("WalkSlow", "Walk", "Run"):
        if kind in names: REPORT["tune_" + kind] = tune_loco(kind)
    if "Roll" in names:
        c0 = build_roll(); REPORT["roll_com0"] = list(c0); REPORT["roll_end_shift"] = END["shift"]
        REPORT["roll_corr"] = {f: [round(v, 4) for v in ROLL["corr"][f]] for f in sorted(ROLL["corr"])}
    for nm in names:
        act, over = build_action(nm)
        REPORT[nm] = {"action": act.name, "frames": CLIPS[nm]["frames"], "loop": CLIPS[nm]["loop"], "max_leg_overreach_m": round(over, 4)}
        if nm in ("Walk", "WalkSlow", "Run"):
            c = loco_cfg(nm); REPORT[nm].update(v=round(c["v"], 4), hz=c["hz"], yc=c["yc"], sweep=round(c["sweep"], 3))
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle") or arm.animation_data.action
    for t in ("csa_solver.py", "csa_author.py"):
        src = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(src).read())
    if "--nosave" not in ARGS:
        bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REPORT, default=str))
