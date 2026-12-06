# JAM-060: Canopy Scout rope CLIMB clips: RopeClimbIdle, RopeClimbUp, RopeClimbDown (loops) and RopeClimbTopOut (one shot, rope -> standing on the ledge).
# Same rig / solver / grip contract as JAM-022 (csa_rope.py) and the 60 Hz export of JAM-050 (csa_strafe.py).
# Blender armature space: forward -Y, character's left +X, up +Z. Unity = (-x, z, -y).
# ROPE: one vertical line through the JAM-022/026 grip point: Blender (XR, YR) = (-0.040, -0.071) (Unity XZ (0.040, 0.071)), in front of her chest.
# Every gripping hand keeps its rope point (JAM-022 GLOC, the centre of the fist) exactly on that line and at a fixed world height while it grips;
# the fingers wrap the 4 cm rope with the JAM-022 finger_hook. Legs: the rope runs between her feet, whose arches clamp it (foot lock); the feet
# are fixed in world while they clamp. Loops: hips TRANSLATE up/down the rope (last frame = first frame moved by the travel D), so Unity's root
# motion (Y not baked) carries the climb. Climb pose at p = 0 is shared by Idle, Up and Down (and TopOut f0): right hand on top.
# Run: Blender -b SourceArt/Blender/CanopyScoutRopeClimb.blend --factory-startup --python-exit-code 1 -P csa_ropeclimb.py -- [Clip ...] [--nosave] [--metrics OUT.json] [--review DIR] [--export]
import bpy, sys, os, math, json
assert bpy.data.filepath.endswith("CanopyScoutRopeClimb.blend"), "JAM-060 works only in CanopyScoutRopeClimb.blend: " + bpy.data.filepath
BUILD = "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build"
__file__ = os.path.join(BUILD, "csa_ropeclimb.py")
src = open(os.path.join(BUILD, "csa_rope.py")).read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, Matrix, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def _opt(k, d=None): return ARGS[ARGS.index(k) + 1] if k in ARGS else d

# ---- solver extension (same patch as csa_strafe.py): per-leg knee pole lg["pole"] ----
_ssrc = open(os.path.join(BUILD, "csa_solver.py")).read()
_fn = _ssrc[_ssrc.index("def solve(spec):"):_ssrc.index("# centre of mass from segment")]
_old = 'pole = Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0))).normalized()'
assert _old in _fn
_fn = _fn.replace(_old, 'pole = (Vector(lg["pole"]) if lg.get("pole") is not None else Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0)))).normalized()')
exec(_fn, K.__dict__)
solve = K.solve

# ---- finger wrap patch: each fist wraps a rope centred on ITS OWN rope point (arm["rc"]), so a hand that leaves the rope keeps a continuous
#      wrap solution while the grip weight blends it open (the JAM-022 hook wraps the fixed rope line, which jumps once the hand is off it) ----
_rsrc = open(os.path.join(BUILD, "csa_rope.py")).read()
_fh = _rsrc[_rsrc.index("def finger_hook(spec, D, P):"):_rsrc.index("K.POST_ARMS = finger_hook")]
assert "hd = S(side, \"Hand\"); C = rope_pt(side)" in _fh
_fh = _fh.replace("hd = S(side, \"Hand\"); C = rope_pt(side)", "hd = S(side, \"Hand\"); C = Vector(a[\"rc\"]) if a.get(\"rc\") is not None else rope_pt(side)")
exec(_fh)
_FCH = {sd: [S(sd, "%s%d" % (fn, i)) for fn in FINGERS + ("Thumb",) for i in (1, 2, 3)] for sd, _ in SIDES}
def finger_blend(spec, D, P):
    """Partial grips: blend each finger joint's LOCAL rotation between the solved full wrap (grip 1) and the open hand (grip 0).
    (Blending per-joint wrap angles that are re-solved from an already-opened parent made joints swing the wrong way, 60+ deg per key.)"""
    arms = spec["arms"]; part = [sd for sd, _ in SIDES if ("grip" in arms[sd] or "open" in arms[sd]) and 1e-4 < arms[sd].get("grip", 0.0) < 0.9999]
    if not part: return finger_hook(spec, D, P)
    g0 = {sd: arms[sd].get("grip", 0.0) for sd in part}; loc = {}
    for gv in (1.0, 0.0):
        Dc, Pc = dict(D), dict(P)
        for sd in part: arms[sd]["grip"] = gv
        finger_hook(spec, Dc, Pc)
        loc[gv] = {b: Dc[PARENT[b]].inverted() @ Dc[b] for sd in part for b in _FCH[sd]}
        if gv == 0.0: Dopen, Popen = Dc, Pc
    for sd in part: arms[sd]["grip"] = g0[sd]
    finger_hook(spec, D, P)                   # non-partial side(s) as usual
    for sd in part:
        for b in _FCH[sd]:
            D[b] = D[PARENT[b]] @ slerp(loc[0.0][b], loc[1.0][b], smooth(g0[sd]))
K.POST_ARMS = finger_blend

KPF = 2                      # keys per 30 fps frame: FBX sampled at 60 Hz (as JAM-050)
JAW_OPEN = 0.8               # rest Jaw Close reads 1.029 on the avatar (JAM-050): open 0.8 deg
# ---- grip contract (JAM-022 / JAM-026): read from the rope actions in this file ----
_ga = bpy.data.actions.get("CanopyScout_RopeHang")
GEO["XR"], GEO["YR"], GEO["ZG"] = [float(v) for v in _ga["jam022_grip_blender"]] if _ga and "jam022_grip_blender" in _ga else (-0.04, -0.0709528848528862, 1.927204309477517)
RX, RY = GEO["XR"], GEO["YR"]
SH_REL = HEAD[S("Left", "Upperarm")].z - HEAD[HIP].z          # shoulder joint height above the hips joint (rest)
FOOTV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
LEGV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Thigh", "Calf", "Knee")) for d in DOM]) for s in ("Left", "Right")}
TORSO = BODY & ~FOOTV["Left"] & ~FOOTV["Right"] & ~LEGV["Left"] & ~LEGV["Right"] & np.array([not any(k in d for k in ("Upperarm", "Forearm", "Elbow")) for d in DOM])
ARMV = BODY & np.array([any(k in d for k in ("Upperarm", "Forearm", "Elbow")) for d in DOM])

def hand_dq(side, beta, az=PALM_AZ):
    """JAM-022 power grip on a vertical rope with the knuckle-line tilt beta (35 deg = overhead hang grip; ~5 deg = low hand at the chest)."""
    sgn = 1 if side == "Left" else -1
    h, ac, n = _hand_axes(side)
    rd = (ac * math.cos(beta) + h * math.sin(beta)).normalized()
    nw = Vector((sgn * -1.0 * math.cos(az), -math.sin(az), 0)).normalized()
    Ml = Matrix((rd, n, rd.cross(n))).transposed(); Z = Vector((0, 0, 1)); Mw = Matrix((Z, nw, Z.cross(nw))).transposed()
    return (Mw @ Ml.transposed()).to_quaternion()

def ease(u): u = max(0.0, min(1.0, u)); return u * u * u * (u * (6 * u - 15) + 10)     # smootherstep: zero velocity and acceleration at both ends
def bump(u): u = max(0.0, min(1.0, u)); return math.sin(math.pi * u) ** 2
def win(p, a, b): return (p - a) / (b - a)
def pbump(p, a, b): return sum(bump(win(p + k, a, b)) for k in (-1, 0, 1))   # periodic window (loops)

# ---------------- shared climb base (p = 0 of every loop, and RopeClimbIdle) ----------------
BASE = {"hip": Vector((-0.012, 0.10, 0.0)),        # hips offset from the rest hips (solved: COM / rope clearance)
        "lean": R(-4), "spine": R(-2), "chest": R(-3),
        "zh": {"Right": None, "Left": None},    # hand rope-point heights at p = 0 (world)
        "ext": 0.95,                            # top-grab arm extension (fraction of upper arm + forearm), matched by both hands in the Up loop
        "feet": {}, "re": -0.80}                # foot clamp at p = 0: ankle z relative to the hips joint
FOOT_CLAMP = {"Left": dict(dx=0.070, dy=0.050, dz=0.045, pitch=R(42), yaw=R(-10), toe=R(12)),
              "Right": dict(dx=-0.070, dy=0.070, dz=0.0, pitch=R(30), yaw=R(10), toe=R(8))}

def hip_world(off): return HEAD[HIP] + off

class Climb:
    """kind: 'up', 'down', 'idle'. D = hips travel per cycle (m, + up). Hands: one reach window per hand per cycle; feet: one free window."""
    def __init__(self, name, kind, N, D):
        self.name, self.kind, self.N, self.D = name, kind, N, D
        self.T = N / FPS
        if kind == "up":
            self.reach = {"Left": (0.38, 0.66), "Right": (0.68, 0.98)}
            self.free = (0.0, 0.38)
        elif kind == "down":
            self.reach = {"Right": (0.03, 0.29), "Left": (0.30, 0.56)}
            self.free = (0.56, 0.98)
        else:
            self.reach = {}; self.free = None
    # hips rise H(p): integral of a smooth periodic velocity (pulses: arm pull, leg drive), H(0) = 0, H(1) = D
    def H(self, p):
        D = self.D
        if self.kind == "up":
            a, b, p1, p2 = 0.55, 0.35, 0.17, 0.68
            f = lambda q: q + a / (4 * math.pi) * math.sin(4 * math.pi * (q - p1)) + b / (2 * math.pi) * math.sin(2 * math.pi * (q - p2))
            return D * (f(p) - f(0.0))
        if self.kind == "down":
            a, p1 = 0.35, 0.28
            f = lambda q: q + a / (2 * math.pi) * math.sin(2 * math.pi * (q - p1))
            return D * (f(p) - f(0.0))
        return 0.0
    def hand(self, side, p):
        """(rope-point world, grip weight, reach progress u or None)"""
        z0 = BASE["zh"][side]; sgn = 1 if side == "Left" else -1
        if side not in self.reach: return Vector((RX, RY, z0)), 1.0, None
        a, b = self.reach[side]
        if p <= a: return Vector((RX, RY, z0)), 1.0, None
        if p >= b: return Vector((RX, RY, z0 + self.D)), 1.0, None
        u = win(p, a, b); e = smooth(u)
        out = math.sin(math.pi * min(1.0, u / 0.85))                   # off the rope around the other fist, back on the line at u = 0.85
        g = 1.0 - smooth(u / 0.40) if u < 0.5 else smooth((u - 0.58) / 0.42)
        return Vector((RX + sgn * 0.10 * out, RY - 0.03 * out, z0 + self.D * e)), g, u
    def foot(self, side, p):
        """(ankle world, pitch, yaw, toe_rel, clamped)"""
        F = BASE["feet"][side]; c = FOOT_CLAMP[side]; sgn = 1 if side == "Left" else -1
        if self.free is None: return F.copy(), c["pitch"], c["yaw"], c["toe"], True
        a, b = self.free
        if p <= a: return F.copy(), c["pitch"], c["yaw"], c["toe"], True
        if p >= b: return F + Vector((0, 0, self.D)), c["pitch"], c["yaw"], c["toe"], True
        u = win(p, a, b); e = ease(u); bu = math.sin(math.pi * u)
        if self.kind == "up":     # unlock: feet part around the rope, knees come up to the chest, lock again higher
            off = Vector((sgn * 0.045 * bu, -0.05 * bu, 0.0))
            pit = c["pitch"] - R(14) * bu
        else:                     # down: the lock loosens (feet part 2 cm) and slides down the rope
            off = Vector((sgn * 0.02 * bu, -0.01 * bu, 0.0))
            pit = c["pitch"] - R(6) * bu
        return F + Vector((0, 0, self.D * e)) + off, pit, c["yaw"], c["toe"], False
    def body(self, p):
        """hips offset (from rest), hips (yaw, lean, roll), spine, chest, head"""
        H = self.H(p); k = self.kind
        if k == "idle":
            br = math.sin(2 * math.pi * p); sw = math.sin(2 * math.pi * p + 0.7)
            off = BASE["hip"] + Vector((0.010 * sw, 0.006 * br, 0.004 * br))
            hr = (R(2.0) * sw, BASE["lean"] + R(0.8) * br, R(-1.5) * sw)
            sp = (R(-1.0) * sw, BASE["spine"] + R(0.8) * br, 0); ch = (R(-1.0) * sw, BASE["chest"] + R(1.2) * math.sin(2 * math.pi * p - 0.6), 0)
            hd = (R(4) * math.sin(2 * math.pi * p + 1.4), R(-10) + R(2) * math.sin(2 * math.pi * p - 0.8), 0)
            return off, hr, sp, ch, hd
        if k == "up":
            tuck = pbump(p, -0.02, 0.42)                  # knees up / arm pull
            lr = math.sin(2 * math.pi * (p - 0.55))            # weight to the holding hand: + = toward her left
            off = BASE["hip"] + Vector((0.012 * lr, 0.03 * tuck, H))
            hr = (R(4) * lr, BASE["lean"] - R(8) * tuck, R(-2.5) * lr)
            sp = (R(-2) * lr, BASE["spine"] + R(9) * tuck, 0); ch = (R(-2) * lr, BASE["chest"] + R(6) * tuck - R(3) * pbump(p, 0.45, 1.0), 0)
            look = R(10) * (pbump(p, 0.36, 0.66) - pbump(p, 0.66, 0.98))   # head follows the reaching hand (left, then right)
            hd = (look, R(-16) + R(6) * tuck, 0)
            return off, hr, sp, ch, hd
        # down
        sq = pbump(p, 0.02, 0.62)                         # legs fold while the lock holds
        lr = math.sin(2 * math.pi * (p - 0.05))
        off = BASE["hip"] + Vector((0.010 * lr, 0.02 * sq, H))
        hr = (R(3) * lr, BASE["lean"] - R(5) * sq, R(-2) * lr)
        sp = (R(-1.5) * lr, BASE["spine"] + R(6) * sq, 0); ch = (R(-1.5) * lr, BASE["chest"] + R(5) * sq, 0)
        look = R(8) * (pbump(p, 0.0, 0.30) - pbump(p, 0.28, 0.56))
        hd = (-look, R(-2) + R(4) * sq, 0)                    # eyes down toward where the hands go
        return off, hr, sp, ch, hd
    def spec(self, p):
        off, hr, sp, ch, hd = self.body(p)
        s = {"hips_off": tuple(off), "hips_rot": hr, "spine": sp, "chest": ch, "head": hd, "head_rel": 0.35, "arms": {}, "legs": {}}
        hipz = hip_world(off).z
        for side, sgn in SIDES:
            rp, g, u = self.hand(side, p)
            s["arms"][side] = climb_arm(side, rp, g, rp.z - (hipz + SH_REL))
            s["arms"][side]["rc"] = rp.copy()
        for side, sgn in SIDES:
            A, pit, yw, toe, cl = self.foot(side, p)
            s["legs"][side] = {"ankle": A, "pitch": pit, "yaw": yw, "toe_flat": False, "toe_rel": toe, "pole": Vector((sgn * 0.30, -1.0, 0.15)), "stance": cl}
        return clamp_reach(s)

def climb_arm(side, rp, g, relz):
    """Arm onto the rope point rp: elbow pole, shoulder shrug and knuckle tilt follow the hand height above the shoulder (relz)."""
    sgn = 1 if side == "Left" else -1
    t = max(0.0, min(1.0, (relz + 0.20) / 0.65))     # 0 = hand at the chest, 1 = full overhead reach
    Q = hand_dq(side, lerp(R(2), R(35), t))
    pole = (sgn * 1.0, lerp(0.25, -0.35, t), lerp(-0.70, -0.15, t))
    return armp(R(60), R(150), R(30), ik=rp - Q @ GLOC[side], ikw=1.0, pole=pole, hand_D=Q, hand_w=1.0,
                curl=1.15, thumb=0.9, thumb_wrap=0.0, shrug=lerp(R(4), R(34), t), grip=g, open=0.5)

REACH_MAX = 0.97
def clamp_reach(s):
    """A reaching (not gripping) hand whose target lies beyond REACH_MAX of the arm is pulled back toward the shoulder along the line to it."""
    _, D_, P_ = solve(s)
    for side in ("Left", "Right"):
        a = s["arms"][side]
        if a.get("grip", 1.0) >= 0.999 and not a.get("reach"): continue
        if a.get("ikw", 0.0) < 0.5 or a.get("ik") is None: continue
        sh = P_[S(side, "Upperarm")]; w = Vector(a["ik"]); v = w - sh; lim = REACH_MAX * (LA1 + LA2)
        if v.length > lim:
            dv = v.normalized() * lim - v
            a["ik"] = w + dv
            if a.get("rc") is not None: a["rc"] = Vector(a["rc"]) + dv
    return s

def arm_ext(spec, P, side):
    a = spec["arms"][side]
    return (Vector(a["ik"]) - P[S(side, "Upperarm")]).length / (LA1 + LA2)

COM_STAND = com_of(IDLE0)       # standing Idle f0 COM (the pose TopOut ends in)
def setup_base(log):
    """Solve the shared p = 0 pose: hips placement (COM over the standing-Idle COM where the rope clearance allows), hand heights from the
    Up loop's top-grab extension, foot lock under the hips."""
    up = CLIPS_C["RopeClimbUp"]
    for it in range(6):
        hz = hip_world(BASE["hip"]).z
        for side, c in FOOT_CLAMP.items():
            BASE["feet"][side] = Vector((RX + c["dx"], RY + c["dy"], hz + BASE["re"] + c["dz"]))
        # hand heights: the Up loop's worst extension per hand = BASE ext
        for side in ("Right", "Left"):
            if BASE["zh"][side] is None: BASE["zh"][side] = hz + SH_REL + (0.45 if side == "Right" else 0.15)
        for side in ("Right", "Left"):
            for k in range(5):
                worst = 0.0
                for f in range(up.N * KPF + 1):
                    p = f / (up.N * KPF); sp = up.spec(p); _, D_, P_ = solve(sp)
                    if up.hand(side, p)[2] is None: worst = max(worst, arm_ext(sp, P_, side))
                BASE["zh"][side] += (BASE["ext"] - worst) * (LA1 + LA2) * 0.95
        com = com_of(CLIPS_C["RopeClimbIdle"].spec(0.0))
        BASE["hip"].z += (COM_STAND.z - com.z)                  # body height relative to the root = standing Idle (no pop into / out of the climb in Y)
        log.append({"it": it, "com": [round(x, 4) for x in com], "hip": [round(x, 4) for x in BASE["hip"]], "zh": {k: round(v, 4) for k, v in BASE["zh"].items()}, "worst_ext": round(worst, 4)})
    return log

# ---------------- clips ----------------
CLIPS_C = {
    "RopeClimbIdle": Climb("RopeClimbIdle", "idle", 60, 0.0),
    "RopeClimbUp": Climb("RopeClimbUp", "up", 30, 0.80),
    "RopeClimbDown": Climb("RopeClimbDown", "down", 36, -0.72),
}

def key_pose(pose, f, prev):
    for bn, (q, loc) in pose.items():
        pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
        if bn in prev and prev[bn].dot(q) < 0: q = -q
        prev[bn] = q
        pb.rotation_quaternion = q; pb.keyframe_insert("rotation_quaternion", frame=f, group=bn)
        if bn == HIP: pb.location = loc; pb.keyframe_insert("location", frame=f, group=bn)
        else: pb.location = (0, 0, 0)

def finish_pose(pose):
    pose["CC_Base_UpperJaw"] = (Quaternion((0, 0, 1), R(JAW_OPEN)), None)
    return pose

def build(name, specfn, NK, loop, props):
    aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = {"arm": 0.0, "leg": 0.0}; ext = {"Left": 0.0, "Right": 0.0}
    for f in range(0, NK + 1):
        sp = specfn(f / NK if loop else f)
        pose, D_, P_ = solve(sp)
        for k, v in sp["_over"].items(): over["arm" if k.endswith("Arm") else "leg"] = max(over["arm" if k.endswith("Arm") else "leg"], v)
        for side in ("Left", "Right"):
            if sp["arms"][side].get("ikw", 0) > 0.5 and sp["arms"][side].get("ik") is not None: ext[side] = max(ext[side], arm_ext(sp, P_, side))
        key_pose(finish_pose(pose), f, prev)
    for fc in act.fcurves:
        for k in fc.keyframe_points: k.interpolation = "LINEAR"
    act.frame_range = (0, NK); act.use_frame_range = True
    try: act.use_cyclic = loop
    except Exception: pass
    act["jam019_loop"] = int(loop); act["jam019_frames"] = NK; act["jam050_fps"] = FPS * KPF
    act["jam022_grip_blender"] = [GEO["XR"], GEO["YR"], GEO["ZG"]]
    for k, v in props.items(): act[k] = v
    return act, over, ext

def build_cycle(c):
    NK = c.N * KPF
    return build(c.name, lambda p: c.spec(p), NK, True, {"jam060_frames30": c.N, "jam060_travel": c.D, "jam060_kind": c.kind})

# ---------------- RopeClimbTopOut: rope -> lip -> press mantle -> standing on the ledge (root motion, one shot) ----------------
TO_N = 60                                  # 30 fps frames (2.0 s), exported at 60 Hz
END_Y = -0.60                              # end root 0.60 m forward of the start root (feet 0.15-0.2 m past the lip)
TO = {}
def path(keys, f):
    """Catmull-Rom through (frame, value) keys; value = float or tuple/Vector (per component)."""
    v0 = keys[0][1]
    if isinstance(v0, (int, float)): return keyed_val(keys, f)
    return Vector([keyed_val([(k, v[i]) for k, v in keys], f) for i in range(len(v0))])
def palm_dq(side, fwd=Vector((0, -1, 0.02)), inward=R(4)):
    """Hand flat on the ledge top: palm down, fingers forward (slightly inward and over the lip)."""
    sgn = 1 if side == "Left" else -1
    h, ac, n = _hand_axes(side)
    hw = (qz(-sgn * inward) @ fwd).normalized(); nw = Vector((0, 0, -1)); nw = (nw - nw.dot(hw) * hw).normalized()
    Ml = Matrix((h, n, h.cross(n))).transposed(); Mw = Matrix((hw, nw, hw.cross(nw))).transposed()
    return (Mw @ Ml.transposed()).to_quaternion()
def palm_off(side):
    h, ac, n = _hand_axes(side); return h * 0.065 + n * 0.020        # palm centre on the skin (n points out of the palm), relative to the Hand head (rest)

def setup_topout():
    up = CLIPS_C["RopeClimbUp"]; idle = CLIPS_C["RopeClimbIdle"]
    ZL = BASE["zh"]["Right"] + 0.10                                  # ledge top: 10 cm above the top fist of the climb idle
    YW = RY - 0.30                                                   # cliff face / lip, 0.30 m in front of the rope
    END = shift(IDLE0, (0.0, END_Y, ZL))
    for sd, sg in SIDES:
        END["legs"][sd] = dict(END["legs"][sd], pole=Vector((sg * 0.12, -1, 0)))
        END["arms"][sd] = dict(END["arms"][sd], ikw=0.0, hand_w=0.0)
    END["head_rel"] = 0.0
    TO.update(ZL=ZL, YW=YW, END=END, up=up, idle=idle, F=11.0, shift=(0.0, END_Y, ZL))
    u11 = up.spec(11 / 30.0); u8 = up.spec(8 / 30.0)
    Fz = BASE["feet"]["Left"].z + up.D
    hz = lambda x, y, zw: Vector((x, y, zw - HEAD[HIP].z))
    E = Vector(END["hips_off"])
    TO["hips"] = [(8, Vector(u8["hips_off"])), (11, Vector(u11["hips_off"])),
                  (16, Vector((0.03, 0.10, u11["hips_off"][2] + 0.15))), (21, Vector((0.06, 0.04, u11["hips_off"][2] + 0.31))), (26, hz(0.07, -0.02, Fz + 0.76)),
                  (32, hz(0.06, -0.05, ZL + 0.0)), (38, hz(0.03, -0.08, ZL + 0.12)), (44, hz(0.0, -0.28, ZL + 0.45)),
                  (50, hz(0.0, -0.50, ZL + 0.80)), (55, E + Vector((0, 0.0, -0.01))), (60, E)]
    def tup(sp, k): return Vector(sp[k])
    def V(a, b=0.0, c=0.0): return Vector((a, b, c))
    TO["hrot"] = [(8, tup(u8, "hips_rot")), (11, tup(u11, "hips_rot")), (16, V(0, R(-6))), (21, V(0, R(3))), (26, V(0, R(10))), (32, V(0, R(32))),
                  (38, V(0, R(55))), (44, V(0, R(36))), (50, V(0, R(14))), (55, V(0, R(3))), (60, Vector(END["hips_rot"]))]
    TO["spine"] = [(8, tup(u8, "spine")), (11, tup(u11, "spine")), (16, V(0, R(3))), (21, V(0, R(4))), (26, V(0, R(6))), (32, V(0, R(10))),
                   (38, V(0, R(14))), (44, V(0, R(10))), (50, V(0, R(4))), (55, V(0, R(1.5))), (60, Vector(END["spine"]))]
    TO["chest"] = [(8, tup(u8, "chest")), (11, tup(u11, "chest")), (16, V(0, R(1))), (21, V(0, R(2))), (26, V(0, R(4))), (32, V(0, R(8))),
                   (38, V(0, R(12))), (44, V(0, R(8))), (50, V(0, R(2))), (55, V(0, R(0))), (60, Vector(END["chest"]))]
    TO["head"] = [(8, tup(u8, "head")), (11, tup(u11, "head")), (16, V(0, R(-22))), (21, V(0, R(-26))), (26, V(0, R(-18))), (32, V(0, R(-14))),
                  (38, V(0, R(-30))), (44, V(0, R(-18))), (50, V(0, R(-6))), (55, V(0, R(-2))), (60, Vector(END["head"]))]
    TO["head_rel"] = [(8, 0.35), (11, 0.35), (32, 0.6), (44, 0.6), (52, 0.2), (60, 0.0)]
    TO["hand"] = {"Left": dict(rope=(11, 22), C=Vector((0.15, YW - 0.07, ZL + 0.008)), lift=(38, 50)),
                  "Right": dict(rope=(16, 26), C=Vector((-0.17, YW - 0.07, ZL + 0.008)), lift=(36, 48))}
    FL = BASE["feet"]["Left"] + Vector((0, 0, up.D)); FR = BASE["feet"]["Right"] + Vector((0, 0, up.D)); cL, cR = FOOT_CLAMP["Left"], FOOT_CLAMP["Right"]
    eL, eR = END["legs"]["Left"], END["legs"]["Right"]
    TO["legs"] = {
        "Right": dict(A=[(26, FR), (28, FR), (31, Vector((-0.18, -0.08, ZL - 0.28))), (33.5, Vector((-0.25, -0.14, ZL - 0.06))),
                         (35.5, Vector((-0.27, -0.23, ZL + 0.11))), (37.5, Vector((-0.24, -0.40, ZL + 0.16))), (41, Vector(eR["ankle"])), (43, Vector(eR["ankle"]))],
                      pitch=[(26, cR["pitch"]), (28, cR["pitch"]), (31, R(40)), (33.5, R(32)), (35.5, R(22)), (37.5, R(10)), (41, eR["pitch"]), (43, eR["pitch"])],
                      yaw=[(26, cR["yaw"]), (28, cR["yaw"]), (37.5, R(-4)), (41, eR["yaw"]), (43, eR["yaw"])], plant=41,
                      pole=Vector((-1.0, -0.5, 0.3))),
        "Left": dict(A=[(26, FL), (28, FL), (34, Vector((0.12, -0.09, ZL - 0.50))), (42, Vector((0.14, -0.10, ZL - 0.22))),
                        (45, Vector((0.13, -0.22, ZL + 0.12))), (48, Vector((0.12, -0.42, ZL + 0.17))), (53, Vector(eL["ankle"])), (55, Vector(eL["ankle"]))],
                     pitch=[(26, cL["pitch"]), (28, cL["pitch"]), (34, R(32)), (42, R(28)), (48, R(10)), (53, eL["pitch"]), (55, eL["pitch"])],
                     yaw=[(26, cL["yaw"]), (28, cL["yaw"]), (42, R(4)), (53, eL["yaw"]), (55, eL["yaw"])], plant=53,
                     pole=Vector((1.0, -0.25, -0.15)))}
    return {"ledge_top_z": round(ZL, 4), "lip_y": round(YW, 4), "end_shift_blender": [0.0, END_Y, round(ZL, 4)]}

def topout_arm(side, f, hipz):
    sgn = 1 if side == "Left" else -1; H = TO["hand"][side]; a0, a1 = H["rope"]; l0, l1 = H["lift"]
    Qp = palm_dq(side); po = palm_off(side); C = H["C"]
    plant = armp(R(40), R(60), R(20), ik=C - Qp @ po, ikw=1.0, pole=(sgn * 0.35, 1.0, -0.25), hand_D=Qp, hand_w=1.0, curl=0.10, thumb=0.05, shrug=R(10))
    if f <= a0:
        rp = Vector((RX, RY, BASE["zh"][side] + (0.0 if side == "Right" else 0.0)))
        if side == "Left" and f > 11: rp = Vector((RX, RY, BASE["zh"][side]))
        a = climb_arm(side, rp, 1.0, rp.z - (hipz + SH_REL)); a["rc"] = rp.copy(); return a
    if f < a1:                                                   # rope -> lip
        u = (f - a0) / (a1 - a0); e = smooth(u)
        rp0 = Vector((RX, RY, BASE["zh"][side]))
        a0s = climb_arm(side, rp0, 1.0, rp0.z - (hipz + SH_REL)); Q0 = Quaternion(a0s["hand_D"])
        Q = slerp(Q0, Qp, smooth(min(1.0, u / 0.8))); off = GLOC[side].lerp(po, smooth(min(1.0, u / 0.8)))
        P = rp0.lerp(C, e) + Vector((sgn * 0.06, 0, 0.14)) * math.sin(math.pi * u)
        a = armp(R(40), R(60), R(20), ik=P - Q @ off, ikw=1.0, pole=tuple(Vector(a0s["pole"]).lerp(Vector(plant["pole"]), e)), hand_D=Q, hand_w=1.0,
                 shrug=lerp(a0s["shrug"], plant["shrug"], e), thumb_wrap=0.0)
        if u < 0.5:
            a.update(grip=1.0 - smooth(u / 0.35), open=0.5 * (1.0 - smooth(u / 0.5)), curl=1.15, thumb=0.9); a["rc"] = P.copy()
        else:
            w = smooth((u - 0.5) / 0.5); a.update(curl=0.10 * w, thumb=0.05 * w)
        a["reach"] = True
        return a
    if f <= l0: return dict(plant, reach=True)
    if f < l1:
        u = (f - l0) / (l1 - l0); pl = dict(plant, ik=Vector(plant["ik"]) + Vector((sgn * 0.04, 0.08, 0.34)) * smooth(min(1.0, u / 0.55)))
        a = lerp_spec(pl, TO["END"]["arms"][side], smooth((u - 0.4) / 0.6)); a["reach"] = True; return a
    return dict(TO["END"]["arms"][side])

def topout_spec(f):
    up, idle = TO["up"], TO["idle"]
    if f <= TO["F"]:                                             # Idle f0 -> the Up cycle's leg unlock, tuck and arm pull (p 0 .. 0.37)
        return clamp_reach(lerp_spec(idle.spec(0.0), up.spec(f / 30.0), smooth(f / 6.0)))
    s = {"hips_off": tuple(path(TO["hips"], f)), "hips_rot": tuple(path(TO["hrot"], f)), "spine": tuple(path(TO["spine"], f)),
         "chest": tuple(path(TO["chest"], f)), "head": tuple(path(TO["head"], f)), "head_rel": path(TO["head_rel"], f), "arms": {}, "legs": {}}
    s["hips_off"] = tuple(Vector(s["hips_off"]) + Vector((0, 0, zcorr(f))))
    hipz = hip_world(Vector(s["hips_off"])).z
    for sd, sg in SIDES: s["arms"][sd] = topout_arm(sd, f, hipz)
    for sd, sg in SIDES:
        L = TO["legs"][sd]
        if f <= 28:
            us = up.spec(min(f, 29.4) / 30.0)["legs"][sd]; s["legs"][sd] = dict(us)
        else:
            pl = f >= L["plant"]
            fa = min(f, L["plant"])                      # a planted foot holds its plant key exactly (no Catmull-Rom overshoot after contact)
            s["legs"][sd] = {"ankle": path(L["A"], fa), "pitch": path(L["pitch"], fa), "yaw": path(L["yaw"], fa), "toe_flat": pl, "toe_rel": 0.0 if pl else R(8),
                             "pole": path([(28, Vector((sg * 0.30, -1.0, 0.15))), (32, L["pole"]), (L["plant"], L["pole"]), (L["plant"] + 8, Vector((sg * 0.12, -1, 0)))], f), "stance": pl}
    if f >= 54: s = lerp_spec(s, TO["END"], smooth((f - 54) / 6.0))
    if f >= TO_N: s = lerp_spec(TO["END"], TO["END"], 0.0)
    return clamp_reach(s)

PLANT_EXT = 0.93
def zcorr(f):
    """Hips lowered (never raised) while a hand is planted on the lip so neither planted arm exceeds PLANT_EXT; solved per key, 1-2-1 smoothed."""
    zc = TO.get("zc")
    if zc is None: return 0.0
    k = f * KPF; i = int(math.floor(k)); t = k - i
    return lerp(zc.get(i, 0.0), zc.get(i + 1, 0.0), t)
def solve_zcorr():
    TO["zc"] = None; raw = {}
    for k in range(TO_N * KPF + 1):
        f = k / KPF
        act_sides = [sd for sd in ("Left", "Right") if TO["hand"][sd]["rope"][1] <= f <= TO["hand"][sd]["lift"][0] + 2]
        if not act_sides: raw[k] = 0.0; continue
        dz = 0.0
        for it in range(12):
            TO["zc"] = {k: dz, k + 1: dz}; sp = topout_spec(f)
            for sd in ("Left", "Right"): sp["arms"][sd].pop("reach", None)
            _, D_, P_ = solve(sp)
            worst = max(arm_ext(sp, P_, sd) for sd in act_sides)
            if worst <= PLANT_EXT + 1e-3: break
            dz -= (worst - PLANT_EXT) * (LA1 + LA2) * 1.1
        raw[k] = min(0.0, dz)
    ks = sorted(raw); sm = dict(raw)
    for _ in range(6):
        sm = {k: min(sm[k], (sm.get(k - 1, sm[k]) + 2 * sm[k] + sm.get(k + 1, sm[k])) / 4) if 0 < k < ks[-1] else sm[k] for k in ks}
    TO["zc"] = sm
    nz = [k for k in ks if sm[k] < -1e-4]
    return {"min_m": round(min(sm.values()), 4), "keys": nz[:1] + nz[-1:]}

def topout_metrics(act):
    sc = bpy.context.scene; arm.animation_data.action = act; NK = TO_N * KPF; ZL, YW = TO["ZL"], TO["YW"]
    pen = (0.0, None, None); clr = (9.0, None, None); coms = []; rots = []
    hand_drift = {"Left": 0.0, "Right": 0.0}; rope_hold = {"Left": 0.0, "Right": 0.0}; foot_drift = {"Left": 0.0, "Right": 0.0}; ref = {}
    for f in range(NK + 1):
        sc.frame_set(f); vl.update(); Pv = eval_mesh_world(); coms.append(com_from_pose())
        rots.append({pb.name: (arm.matrix_world.to_quaternion() @ pb.matrix.to_quaternion()) for pb in arm.pose.bones})
        inside = (Pv[:, 1] < YW) & (Pv[:, 2] < ZL)
        if inside.any():
            d = np.minimum(YW - Pv[inside, 1], ZL - Pv[inside, 2]); i = int(np.argmax(d))
            if d[i] > pen[0]: pen = (float(d[i]), f, DOM[np.where(inside)[0][i]])
        ff = f / KPF
        for sd in ("Left", "Right"):
            H = TO["hand"][sd]
            if ff <= H["rope"][0]:
                q = pose_hand_rp(sd); rope_hold[sd] = max(rope_hold[sd], math.hypot(q.x - RX, q.y - RY), abs(q.z - BASE["zh"][sd]))
            if H["rope"][1] <= ff <= H["lift"][0]:
                pb = arm.pose.bones[S(sd, "Hand")]; Dq = (pb.matrix.to_quaternion()) @ RR[pb.name].inverted(); c = (arm.matrix_world @ pb.head) + Dq @ palm_off(sd)
                if sd + "h" not in ref: ref[sd + "h"] = c
                hand_drift[sd] = max(hand_drift[sd], (c - ref[sd + "h"]).length, abs(c.z - ZL))
            if ff >= TO["legs"][sd]["plant"]:
                a = arm.matrix_world @ arm.pose.bones[S(sd, "Foot")].head
                if sd + "f" not in ref: ref[sd + "f"] = a
                foot_drift[sd] = max(foot_drift[sd], (a - ref[sd + "f"]).length)
        if ff <= 16:
            d, i = rope_dist(Pv, TORSO)
            if d < clr[0]: clr = (d, f, DOM[i])
    steps = {}
    for f in range(NK):
        for bn, q in rots[f].items():
            q2 = rots[f + 1][bn]; ang = math.degrees(2 * math.acos(min(1.0, abs(q.dot(q2)))))
            if ang > steps.get(bn, (0, 0))[0]: steps[bn] = (round(ang, 2), f)
    FING = ("Thumb", "Index", "Mid", "Ring", "Pinky")
    worst_b = sorted([kv for kv in steps.items() if not any(k in kv[0] for k in FING)], key=lambda kv: -kv[1][0])[:5]
    # final pose vs standing Idle f0 shifted by the end shift
    sc.frame_set(NK); vl.update(); Pend = eval_mesh_world()
    arm.animation_data.action = bpy.data.actions["CanopyScout_Idle"]; sc.frame_set(0); vl.update(); Pid = eval_mesh_world() + np.array(TO["shift"])
    arm.animation_data.action = act; sc.frame_set(0)
    dc = coms[-1] - coms[0]
    return {"frames30": TO_N, "keys60": NK, "len_s": round(TO_N / FPS, 4), "ledge_top_z": round(ZL, 4), "lip_y": round(YW, 4),
            "authored_end_shift_blender": [round(x, 4) for x in TO["shift"]], "com_delta_blender": [round(x, 4) for x in dc],
            "ledge_penetration_mm": [round(pen[0] * 1000, 1), pen[1], pen[2]], "torso_rope_clearance_mm_while_on_rope": [round(clr[0] * 1000, 1), clr[1], clr[2]],
            "rope_hand_offset_mm": {k: round(v * 1000, 2) for k, v in rope_hold.items()}, "ledge_hand_drift_mm": {k: round(v * 1000, 2) for k, v in hand_drift.items()},
            "ledge_foot_drift_mm": {k: round(v * 1000, 2) for k, v in foot_drift.items()}, "end_vs_idle_max_mm": round(float(np.abs(Pend - Pid).max()) * 1000, 3),
            "worst_bone_step_deg": worst_b}

def ledge_obj():
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, TO["YW"] - 1.0, TO["ZL"] - 0.4)); o = bpy.context.object; o.name = "CSA_Ledge"
    o.dimensions = (2.2, 2.0, 0.8); o.color = (0.45, 0.42, 0.38, 1); return [o]

# ---------------- measurement ----------------
def pose_hand_rp(side):
    """World rope point of the posed hand (fist centre, JAM-022 GLOC) from the evaluated armature."""
    pb = arm.pose.bones[S(side, "Hand")]; M = arm.matrix_world
    Dq = (M.to_quaternion() @ pb.matrix.to_quaternion()) @ RR[pb.name].inverted()
    return (M @ pb.head) + Dq @ GLOC[side]

def rope_dist(Pv, mask):
    if not mask.any(): return 9.0, None
    d = np.hypot(Pv[mask, 0] - RX, Pv[mask, 1] - RY) - ROPE_R
    i = int(np.argmin(d)); return float(d[i]), int(np.where(mask)[0][i])

def cycle_metrics(c, act):
    sc = bpy.context.scene; arm.animation_data.action = act; NK = c.N * KPF
    Ps, rots, coms, hands, rp = [], [], [], [], []
    for f in range(NK + 1):
        sc.frame_set(f); vl.update(); Ps.append(eval_mesh_world())
        rots.append({pb.name: (arm.matrix_world.to_quaternion() @ pb.matrix.to_quaternion()) for pb in arm.pose.bones})
        coms.append(com_from_pose()); rp.append({s: pose_hand_rp(s) for s in ("Left", "Right")})
        hands.append({s: (arm.matrix_world @ arm.pose.bones[S(s, "Hand")].head) for s in ("Left", "Right")})
    D3 = np.array([0, 0, c.D])
    seam = float(np.abs(Ps[NK] - (Ps[0] + D3)).max())
    acc = lambda a, b, cc: float(np.abs(a - 2 * b + cc).max())
    seam_acc = acc(Ps[1] + D3, Ps[NK], Ps[NK - 1]); in_acc = max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, NK))
    # hands: horizontal offset of the fist centre from the rope line, and vertical slip, while gripping (grip weight 1)
    hoff = {"Left": 0.0, "Right": 0.0}; slip = {"Left": 0.0, "Right": 0.0}
    for s in ("Left", "Right"):
        ref = None
        for f in range(NK + 1):
            tgt, g, u = c.hand(s, f / NK)
            if u is not None: ref = None; continue
            q = rp[f][s]; hoff[s] = max(hoff[s], math.hypot(q.x - RX, q.y - RY))
            slip[s] = max(slip[s], abs(q.z - tgt.z))
    # feet: ankle drift while the lock holds
    fslip = {"Left": 0.0, "Right": 0.0}
    for f in range(NK + 1):
        sc.frame_set(f)
        for s in ("Left", "Right"):
            A, _, _, _, cl = c.foot(s, f / NK)
            if cl:
                fslip[s] = max(fslip[s], ((arm.matrix_world @ arm.pose.bones[S(s, "Foot")].head) - A).length)
    # rope clearance (negative = the rope cylinder intersects): torso/head, arms, legs (thigh/calf), feet (lock contact)
    clr = {"torso": (9, None), "arms": (9, None), "legs": (9, None), "feetL": (9, None), "feetR": (9, None)}
    for f in range(0, NK + 1, 2):
        for k, m in (("torso", TORSO), ("arms", ARMV), ("legs", LEGV["Left"] | LEGV["Right"]), ("feetL", FOOTV["Left"]), ("feetR", FOOTV["Right"])):
            d, i = rope_dist(Ps[f], m)
            if d < clr[k][0]: clr[k] = (round(d * 1000, 1), f, DOM[i] if i is not None else None)
    steps = {}
    for f in range(NK):
        for bn, q in rots[f].items():
            q2 = rots[f + 1][bn]; ang = math.degrees(2 * math.acos(min(1.0, abs(q.dot(q2)))))
            if ang > steps.get(bn, (0, 0))[0]: steps[bn] = (round(ang, 2), f)
    FING = ("Thumb", "Index", "Mid", "Ring", "Pinky")
    worst_b = sorted([kv for kv in steps.items() if not any(k in kv[0] for k in FING)], key=lambda kv: -kv[1][0])[:5]
    worst_f = sorted([kv for kv in steps.items() if any(k in kv[0] for k in FING) and not kv[0].endswith("_end")], key=lambda kv: -kv[1][0])[:3]
    dc = coms[NK] - coms[0]
    sc.frame_set(0)
    hand0 = {s: [round(v, 4) for v in hands[0][s]] for s in hands[0]}
    return {"frames30": c.N, "keys60": NK, "len_s": round(c.T, 4), "travel_m": round(dc.z, 4), "com_xy_drift_mm": round(math.hypot(dc.x, dc.y) * 1000, 2),
            "speed_mps": round(dc.z / c.T, 4) if c.T else 0.0, "com0": [round(x, 4) for x in coms[0]],
            "seam_pos_mm": round(seam * 1000, 3), "seam_accel_mm": round(seam_acc * 1000, 2), "interior_accel_max_mm": round(in_acc * 1000, 2),
            "hand_rope_offset_mm": {k: round(v * 1000, 2) for k, v in hoff.items()}, "hand_vertical_slip_mm": {k: round(v * 1000, 2) for k, v in slip.items()},
            "foot_lock_drift_mm": {k: round(v * 1000, 2) for k, v in fslip.items()}, "rope_clearance_mm": clr,
            "worst_bone_step_deg": worst_b, "worst_finger_step_deg": worst_f, "hand_bone_f0_blender": hand0,
            "hand_rp_f0_blender": {s: [round(v, 4) for v in rp[0][s]] for s in rp[0]}}

# ---------------- review: rows = front, side, three-quarter; camera follows the hips; rope drawn ----------------
def rope_obj(z0=-1.0, z1=7.0):
    import bmesh
    for n in ("CSA_ClimbRope",):
        ob = bpy.data.objects.get(n)
        if ob: bpy.data.objects.remove(ob, do_unlink=True)
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=16, radius1=ROPE_R, radius2=ROPE_R, depth=z1 - z0)
    me = bpy.data.meshes.new("CSA_ClimbRope"); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("CSA_ClimbRope", me); bpy.context.scene.collection.objects.link(ob)
    ob.location = (RX, RY, (z0 + z1) / 2); ob.color = (0.75, 0.50, 0.18, 1); return ob

def review(names, out_dir, extra=None):
    sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
    import bx_review
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"; sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
    sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
    sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
    mesh.color = (0.85, 0.80, 0.72, 1)
    for n in ("CSA_RopeGuide", "CSA_KnifePlaceholder"):
        o = bpy.data.objects.get(n)
        if o: o.hide_render = True
    rope = rope_obj()
    cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"
    VIEWS = {"front": Vector((0, -1, 0.0)), "side": Vector((-1, 0, 0.0)), "3q": Vector((-0.75, -0.85, 0.35)), "back": Vector((0, 1, 0.12)), "3qb": Vector((-0.7, 0.75, 0.6))}
    out = {}
    for nm in names:
        act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act
        NK = int(act["jam019_frames"]); extra_objs = extra(nm) if extra else []
        frames = sorted(set(int(round(NK * k / 8)) for k in range(9 if not act["jam019_loop"] else 8)))
        paths, labels = [], []
        vset = ("side", "back", "3qb") if nm == "RopeClimbTopOut" else ("front", "side", "3q")
        for v in vset:
            for f in frames:
                sc.frame_set(f); vl.update()
                d = VIEWS[v].normalized()
                hip = arm.matrix_world @ arm.pose.bones[HIP].head
                ctr = Vector((hip.x * 0.5 + RX * 0.5, hip.y * 0.5 + RY * 0.5, hip.z + 0.12)); cam.data.ortho_scale = 2.5 if act["jam019_loop"] else 3.0
                cam.location = ctr + d * 8.0; cam.data.clip_start, cam.data.clip_end = 0.1, 30
                cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
                sc.render.resolution_x = sc.render.resolution_y = 330
                p = os.path.join(out_dir, "_%s_%s_f%03d.png" % (nm, v, f)); sc.render.filepath = p
                bpy.ops.render.render(write_still=True); paths.append(p); labels.append("%s f%d (%.2fs)" % (v, f, f / (FPS * KPF)))
        sheet = bx_review._tile(paths, 3, len(frames), os.path.join(out_dir, "CanopyScout_%s_sheet.png" % nm), labels)
        for p in paths: os.remove(p)
        for o in extra_objs: bpy.data.objects.remove(o, do_unlink=True)
        out[nm] = {"sheet": sheet, "frames": frames}
    bpy.data.objects.remove(rope, do_unlink=True)
    return out

def export(names):
    """One FBX per clip (armature only), csa_strafe.py settings; the scene runs at 60 fps for the bake so Unity imports 60 Hz keys."""
    OUT = "/Users/lewis/Documents/GameJam2026/Assets/_Game/Art/Animations/CanopyScout"
    sc = bpy.context.scene; fps0 = sc.render.fps
    for o in bpy.data.objects: o.select_set(False)
    arm.hide_set(False); arm.select_set(True); vl.objects.active = arm
    res = {}
    try:
        sc.render.fps = FPS * KPF
        for nm in names:
            act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act
            n = int(act["jam019_frames"]); sc.frame_start, sc.frame_end = 0, n
            fp = os.path.join(OUT, "CanopyScout_%s.fbx" % nm); sc.name = nm
            bpy.ops.export_scene.fbx(filepath=fp, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False,
                                     use_armature_deform_only=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                                     bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
            res[nm] = {"bytes": os.path.getsize(fp), "keys": n + 1, "fps": sc.render.fps}
    finally:
        sc.render.fps = fps0; sc.name = "Scene"; arm.animation_data.action = bpy.data.actions["CanopyScout_Idle"]; sc.frame_start, sc.frame_end = 0, 90
    return res

if __name__ == "__main__" or True:
    REP = {"grip_blender": [GEO["XR"], GEO["YR"], GEO["ZG"]]}
    want = [a for a in ARGS if not a.startswith("-") and a.startswith("RopeClimb")]
    REP["base_log"] = setup_base([])
    REP["base"] = {"hip": [round(x, 4) for x in BASE["hip"]], "zh": BASE["zh"], "feet": {k: [round(x, 4) for x in v] for k, v in BASE["feet"].items()}}
    names = [n for n in CLIPS_C if not want or n in want]
    if "RopeClimbTopOut" in want and "RopeClimbUp" not in names: pass
    MET = {}
    for nm in names:
        act, over, ext = build_cycle(CLIPS_C[nm])
        REP[nm] = {"overreach_m": {k: round(v, 4) for k, v in over.items()}, "arm_ext_max": {k: round(v, 4) for k, v in ext.items()}}
        if "--metrics" in ARGS: MET[nm] = cycle_metrics(CLIPS_C[nm], act); REP[nm]["metrics"] = MET[nm]
    if not want or "RopeClimbTopOut" in want:
        REP["topout_setup"] = setup_topout(); REP["topout_zcorr"] = solve_zcorr()
        act, over, ext = build("RopeClimbTopOut", lambda f: topout_spec(f / KPF), TO_N * KPF, False,
                               {"jam060_frames30": TO_N, "jam060_end_shift": list(TO["shift"]), "jam060_ledge_top": TO["ZL"], "jam060_lip_y": TO["YW"]})
        names.append("RopeClimbTopOut")
        REP["RopeClimbTopOut"] = {"overreach_m": {k: round(v, 4) for k, v in over.items()}, "arm_ext_max": {k: round(v, 4) for k, v in ext.items()}}
        if "--metrics" in ARGS: MET["RopeClimbTopOut"] = topout_metrics(act); REP["RopeClimbTopOut"]["metrics"] = MET["RopeClimbTopOut"]
    if "--metrics" in ARGS:
        out = _opt("--metrics"); os.makedirs(os.path.dirname(out), exist_ok=True); json.dump(MET, open(out, "w"), indent=1, default=str)
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_ropeclimb.py"):
        p = os.path.join(BUILD, t); tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    if "--export" in ARGS: REP["export"] = export(names)
    if "--review" in ARGS: REP["review"] = review(names, _opt("--review"), extra=lambda nm: ledge_obj() if nm == "RopeClimbTopOut" else [])
    print("RESULT " + json.dumps(REP, default=str))
