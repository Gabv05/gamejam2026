# JAM-033: Canopy Scout knife set (placeholder knife, RIGHT hand, forward/hammer grip, blade out of the thumb side).
# Clips (30 fps, in place, no root motion): KnifeGrip (15 f static loop, only R fingers+thumb differ from the bind pose),
# KnifeSlash1/2/3 (ground combo, start/end in the shared READY stance, legs planted = Idle legs, hips do not travel),
# KnifeAirSlash1/2/3 (air combo, start/end at FallLeap f0 with the knife grip).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_knife.py -- [--nosave] [--saveas PATH] [--metrics OUT.json] [Clip ...]
# Same rig/solver/conventions as JAM-019..029 (csa_solver.py): Blender armature space forward -Y, left +X, up +Z, armature at identity.
# Right arm: two-bone IK on a wrist target given in REST-CHEST space (moves with Spine02, so chest twist carries the arc), pole in armature space;
# the forearm roll (kpron), wrist flex (kflex, about the hand curl axis) and wrist deviation (kdev, about the palm normal) are solved at each key so
# the blade points along the key's 'kblade' (rest-chest space), with a cost on forearm twist / flex / deviation; frames between keys interpolate
# every scalar with a flat-ended monotone cubic (no overshoot, zero velocity at the clip ends).
# Knife (placeholder): handle 0.11 m x 3 cm, blade 0.22 m. Socket = grip centre on the handle axis; +Y blade, +Z knuckle side (see KNIFE_*).
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_batches.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, Matrix, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def _opt(k, d=None):
    return ARGS[ARGS.index(k) + 1] if k in ARGS else d
prepare()
RH, RF, RU, SP = "CC_Base_R_Hand", "CC_Base_R_Forearm", "CC_Base_R_Upperarm", "CC_Base_Spine02"

# ---------------- knife geometry in the REST hand frame ----------------
KN_R, KN_HANDLE, KN_BLADE = 0.015, 0.11, 0.22
KN_BETA = R(20)                     # handle runs obliquely across the palm: heel/pinky side -> index knuckle (power grip)
KN_GH, KN_GN = 0.068, 0.047         # handle axis point: along the hand (wrist->knuckles), off the palm (palm skin 0.026 + r 0.015 + 0.006)
_h, _ac, _n = _hand_axes("Right")
KB = (_ac * math.cos(KN_BETA) + _h * math.sin(KN_BETA)).normalized()   # blade direction (pinky side -> index/thumb side)
KE = (_h - _h.dot(KB) * KB).normalized()                               # knuckle side, perpendicular to the blade
KG0 = HEAD[RH] + _h * KN_GH + _n * KN_GN                               # a point on the handle axis
# centre the fist on the handle: finger roots projected on the axis
_pr = [(HEAD[S("Right", f + "1")] - KG0).dot(KB) for f in FINGERS]
KN_SHIFT = (max(_pr) + min(_pr)) / 2.0
KG = KG0 + KB * KN_SHIFT                                               # grip centre = socket origin
KN_GUARD = max(_pr) - KN_SHIFT + 0.011 + 0.012                         # index edge + finger half-thickness + thumb room
KN_POMMEL = KN_GUARD - KN_HANDLE
KN_TIP = KN_GUARD + KN_BLADE
KX = KB.cross(KE)                                                       # flat normal
K_REST = Matrix((KX, KB, KE)).transposed().to_4x4(); K_REST.translation = KG   # knife object: local X flat, Y blade, Z knuckle side

def line_d(p, C, d):
    v = p - C; return (v - v.dot(d) * d).length

# ---------------- grip: fingers wrap the handle (computed once in the rest hand frame) ----------------
GRIP_LOCAL = {}
GRIP_JSON = os.path.join(os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", "csa_knife_grip.json")
def compute_grip():
    """Grip solved in Unity muscle space (every R finger muscle inside -1..1, see csa_knife_grip.json log): Unity world deltas vs bind are
    converted to Blender armature space (u = M v, M = [[-1,0,0],[0,0,1],[0,-1,0]], R_b = M^T R_u M) and stored as parent-relative deltas."""
    import json as _j
    data = _j.load(open(GRIP_JSON))["unity_delta"]
    M = Matrix(((-1, 0, 0), (0, 0, 1), (0, -1, 0)))
    D = {}
    for b, m in data.items():
        Ru = Matrix((m[0:3], m[3:6], m[6:9]))
        D[b] = (M.transposed() @ Ru @ M).to_quaternion().normalized()
    P = {RH: HEAD[RH].copy()}
    order = [RH] + [S("Right", "%s%d" % (fn, i)) for fn in ("Thumb",) + tuple(FINGERS) for i in (1, 2, 3)]
    for b in order[1:]:
        par = PARENT[b]; GRIP_LOCAL[b] = (D[par].inverted() @ D[b]).normalized()
        P[b] = P[par] + D[par] @ (HEAD[b] - HEAD[par])
    rep = {}
    for fn in FINGERS:
        b2, b3 = S("Right", fn + "2"), S("Right", fn + "3")
        tip = P[b3] + D[b3] @ (TAIL[b3] - HEAD[b3])
        rep[fn] = round((min(line_d(P[b2].lerp(P[b3], k / 8), KG, KB) for k in range(9)) - KN_R) * 1000, 1)
        rep[fn + "_tip"] = round((line_d(tip, KG, KB) - KN_R) * 1000, 1)
    t3 = S("Right", "Thumb3"); ttip = P[t3] + D[t3] @ (TAIL[t3] - HEAD[t3])
    rep["thumb_tip_mm"] = round((line_d(ttip, KG, KB) - KN_R) * 1000, 1)
    return rep
GRIP_REP = compute_grip()

def swing_twist(q, axis):
    p = Vector((q.x, q.y, q.z)).dot(axis)
    return math.degrees(2 * math.atan2(p, q.w)) if abs(q.w) > 1e-9 or abs(p) > 1e-9 else 0.0
def wrapdeg(a): return (a + 180.0) % 360.0 - 180.0

AXF = rdir(RF); AXU = rdir(RU)
def knife_hook(spec, D, P):
    a = spec["arms"]["Right"]
    lo, hd = RF, RH
    ax = (P[hd] - P[lo]).normalized()
    D[lo] = qa(ax, a.get("kpron", 0.0)) @ D[lo]
    hf = HAND["Right"]
    D[hd] = D[lo] @ qa(hf["n"], a.get("kdev", 0.0)) @ qa(hf["curl"], a.get("kflex", 0.0)) @ qa(hf["curl"], a.get("wrist", 0.0)) @ qa(hf["h"], a.get("wrist_roll", 0.0))
    for fn in FINGERS + ("Thumb",):
        for i in (1, 2, 3):
            b = S("Right", "%s%d" % (fn, i)); par = PARENT[b]
            P[b] = P[par] + D[par] @ (HEAD[b] - HEAD[par]); D[b] = D[par] @ GRIP_LOCAL[b]
    spec["_fore_twist"] = wrapdeg(swing_twist(D[RU].inverted() @ D[lo], AXF))
    spec["_up_twist"] = wrapdeg(swing_twist(D["CC_Base_R_Clavicle"].inverted() @ D[RU], AXU))
K.POST_ARMS = knife_hook

# ---------------- spec helpers ----------------
REACH = 0.95
SH_R = HEAD[RU].copy()
def W(az, el, r):
    """Wrist target in rest-chest space from the right shoulder: az deg (+ = toward the character's left), el deg (+ = up), r = fraction of arm length."""
    a, e = R(az), R(el)
    return SH_R + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * r * (LA1 + LA2)
def karm(L, pole, blade, edge=None, ikw=1.0, **kw):
    d = armp(R(30), R(20), R(60), ik=Vector(L), ikw=ikw, pole=tuple(pole), kblade=tuple(Vector(blade).normalized()),
             kedge=tuple(Vector(edge).normalized()) if edge is not None else (0.0, 0.0, 0.0), kpron=0.0, kflex=0.0, kdev=0.0,
             wrist=0.0, wrist_roll=0.0, twist=0.0, pron=0.0, shrug=0.0, sfwd=0.0, curl=0.35, thumb=0.3)
    d.update(kw); return d
def larm(abd, swing, elbow, shrug=R(3), sfwd=R(4), twist=R(20), wrist=R(10), curl=0.75):
    return armp(abd, swing, elbow, shrug=shrug, sfwd=sfwd, twist=twist, wrist=wrist, curl=curl, thumb=0.5, pron=0.0, wrist_roll=0.0)
def body(hips_off, hips_rot, spine, chest, head, right, left, legs):
    return {"hips_off": tuple(hips_off), "hips_rot": tuple(hips_rot), "spine": tuple(spine), "chest": tuple(chest), "head": tuple(head), "head_rel": 0.0,
            "arms": {"Right": right, "Left": left}, "legs": legs}
def copyspec(s): return lerp_spec(s, s, 0.0)

def chest_frame(spec):
    t = copyspec(spec); t["arms"]["Right"]["ikw"] = 0.0
    _, D, P = solve(t)
    return D[SP], P[SP]
def world_spec(spec):
    """Resolve the right-arm wrist target and blade direction from rest-chest space into armature space (+ reach clamp)."""
    s = copyspec(spec); a = s["arms"]["Right"]
    Dc, Pc = chest_frame(s)
    T = Pc + Dc @ (Vector(a["ik"]) - HEAD[SP])
    t = copyspec(s); t["arms"]["Right"]["ikw"] = 0.0; _, D0, P0 = solve(t)
    sh = P0[RU]; v = T - sh; L = (LA1 + LA2) * REACH
    s["_clamped"] = 0.0
    if v.length > L: s["_clamped"] = v.length - L; T = sh + v.normalized() * L
    a["ik"] = T; a["_blade_w"] = Dc @ Vector(a["kblade"]); a["_edge_w"] = Dc @ Vector(a.get("kedge", (0, 0, 0)))
    return s

def blade_of(D):
    return D[RH] @ KB
def solve_knife_angles(spec, prev=None):
    """Grid + refine over (kpron, kflex, kdev) for one key; cost = blade angle error + effort (forearm twist rel. upper arm, flex, deviation)."""
    s = world_spec(spec); a = s["arms"]["Right"]; want = a["_blade_w"].normalized()
    a.update(kpron=0.0, kflex=0.0, kdev=0.0)
    _, D, P = solve(copyspec(s))
    Dlo0 = D[RF].copy(); Dup = D[RU].copy(); ax = (P[RH] - P[RF]).normalized(); hf = HAND["Right"]
    ew = a["_edge_w"]; has_e = ew.length > 1e-6
    def ev(pr, fl, dv):
        Dlo = qa(ax, pr) @ Dlo0
        Dh = Dlo @ qa(hf["n"], dv) @ qa(hf["curl"], fl)
        b = Dh @ KB
        ang = math.degrees(b.angle(want))
        ange = 0.0
        if has_e:
            e = Dh @ KE; ep = ew - ew.dot(b) * b
            ange = math.degrees(e.angle(ep)) if ep.length > 1e-6 else 0.0
        tw = wrapdeg(swing_twist(Dup.inverted() @ Dlo, AXF))
        c = ang + 0.5 * ange + 0.25 * max(0.0, abs(tw) - 80) + 0.02 * abs(tw) + 0.03 * abs(fl) + 0.15 * abs(dv) + 0.3 * max(0.0, abs(dv) - 25)
        if prev is not None: c += 0.08 * abs(wrapdeg(math.degrees(pr) - prev[0]))
        return c, ang, tw
    best = None
    for pr in range(-150, 151, 10):
        for fl in range(-60, 61, 10):
            for dv in range(-33, 34, 6):
                c, ang, tw = ev(R(pr), R(fl), R(dv))
                if best is None or c < best[0]: best = (c, pr, fl, dv, ang, tw)
    for step in (4, 1.5, 0.5):
        c0, pr0, fl0, dv0 = best[:4]
        for pr in (pr0 - step, pr0, pr0 + step):
            for fl in (fl0 - step, fl0, fl0 + step):
                for dv in (dv0 - step, dv0, dv0 + step):
                    if abs(dv) > 34 or abs(fl) > 65: continue
                    c, ang, tw = ev(R(pr), R(fl), R(dv))
                    if c < best[0]: best = (c, pr, fl, dv, ang, tw)
    return {"kpron": R(best[1]), "kflex": R(best[2]), "kdev": R(best[3]), "err_deg": round(best[4], 1), "fore_twist": round(best[5], 1), "pron_deg": best[1]}

def key_candidates(spec, keep=250):
    """Grid over (kpron, kflex, kdev) for one key; returns the `keep` cheapest (cost, pr, fl, dv, blade_err, fore_twist) in degrees."""
    s = world_spec(spec); a = s["arms"]["Right"]; want = a["_blade_w"].normalized(); ew = a["_edge_w"]; has_e = ew.length > 1e-6
    a.update(kpron=0.0, kflex=0.0, kdev=0.0)
    _, D, P = solve(copyspec(s))
    Dlo0 = D[RF].copy(); Dup = D[RU].copy(); ax = (P[RH] - P[RF]).normalized(); hf = HAND["Right"]
    out = []
    for pr in [x * 7.5 for x in range(-20, 21)]:
        Dlo = qa(ax, R(pr)) @ Dlo0
        tw = wrapdeg(swing_twist(Dup.inverted() @ Dlo, AXF))
        for fl in [x * 7.5 for x in range(-8, 9)]:
            for dv in [x * 5.0 for x in range(-6, 7)]:
                Dh = Dlo @ qa(hf["n"], R(dv)) @ qa(hf["curl"], R(fl)); b = Dh @ KB
                ang = math.degrees(b.angle(want)); ange = 0.0
                if has_e:
                    e = Dh @ KE; ep = ew - ew.dot(b) * b
                    ange = math.degrees(e.angle(ep)) if ep.length > 1e-6 else 0.0
                c = (ang + 0.5 * ange + 0.25 * max(0.0, abs(tw) - 80) + 0.02 * abs(tw) + 0.06 * abs(fl) + 0.3 * max(0.0, abs(fl) - 45)
                     + 0.15 * abs(dv) + 0.3 * max(0.0, abs(dv) - 25))
                out.append((c, pr, fl, dv, ang, tw))
    out.sort(key=lambda x: x[0])
    return out[:keep]
RATE_W = 0.35   # cost per (deg/frame) of forearm roll, wrist flex and 1.5 x deviation between keys

# flat-ended monotone cubic (Fritsch-Carlson); zero slope at the first/last key and at local extrema
def mono0(points, f):
    xs = [p[0] for p in points]; ys = [p[1] for p in points]
    if f <= xs[0]: return ys[0]
    if f >= xs[-1]: return ys[-1]
    n = len(xs); d = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(n - 1)]
    m = [0.0] + [0.0 if d[i - 1] * d[i] <= 0 else (d[i - 1] * (xs[i + 1] - xs[i]) + d[i] * (xs[i] - xs[i - 1])) / (xs[i + 1] - xs[i - 1]) for i in range(1, n - 1)] + [0.0]
    for i in range(n - 1):
        if d[i] == 0: m[i] = m[i + 1] = 0.0
        else:
            a, b = m[i] / d[i], m[i + 1] / d[i]; hh = a * a + b * b
            if hh > 9: t = 3 / math.sqrt(hh); m[i] = t * a * d[i]; m[i + 1] = t * b * d[i]
    for i in range(n - 1):
        if xs[i] <= f <= xs[i + 1]:
            h = xs[i + 1] - xs[i]; t = (f - xs[i]) / h
            return ((2*t**3 - 3*t**2 + 1) * ys[i] + (t**3 - 2*t**2 + t) * h * m[i] + (-2*t**3 + 3*t**2) * ys[i + 1] + (t**3 - t**2) * h * m[i + 1])

def interp(keys, f):
    fs = [k[0] for k in keys]
    if f <= fs[0]: return copyspec(keys[0][1])
    if f >= fs[-1]: return copyspec(keys[-1][1])
    i0 = max(i for i, x in enumerate(fs) if x <= f)
    def L(vals):
        x = vals[i0]
        if isinstance(x, dict):
            ks = []
            for v in vals:
                for k in (v or {}):
                    if not k.startswith("_") and k not in ks: ks.append(k)
            return {k: L([(v.get(k, DEF.get(k)) if isinstance(v, dict) else None) for v in vals]) for k in ks}
        if any(v is None for v in vals) or isinstance(x, (bool, str, Quaternion)): return x
        if isinstance(x, (Vector, tuple, list)):
            r = [L([v[j] for v in vals]) for j in range(len(x))]
            return Vector(r) if isinstance(x, Vector) else tuple(r)
        return mono0(list(zip(fs, [float(v) for v in vals])), f)
    return L([k[1] for k in keys])

# ---------------- poses ----------------
IDLE_LEGS = copyspec(IDLE0)["legs"]
def LA(abd, swing, elbow, **kw): return larm(R(abd), R(swing), R(elbow), **kw)
READY_HIPS = ((0.0, 0.01, -0.045), (R(-5), R(4), 0))
READY_W = dict(az=-15, el=-28, r=0.78, pole=(-0.6, 0.3, -0.75), blade=(0.1, -0.5, 0.86), edge=(0.0, -1.0, 0.0))
def mk(base, az, el, r, pole, blade, edge, cyaw=0.0, clean=0.0, croll=0.0, left=None, hips_off=None, hips_rot=None, head=None, legs=None, ikw=1.0, rkw=None):
    """One beat: wrist W(az, el, r) in rest-chest space, total chest yaw/lean/roll (deg) split spine 60% / chest 40% (Spine02 = UpperChest +-20); world-stabilised head."""
    sp = (R(cyaw) * 0.6, R(clean) * 0.6 + R(2), R(croll) * 0.6)
    ch = (R(cyaw) * 0.4, R(clean) * 0.4 + R(1), R(croll) * 0.4)
    hd = head if head is not None else (R(cyaw) * 0.2, R(-4) - R(clean) * 0.1, 0)
    ra = karm(W(az, el, r), pole, blade, edge, ikw=ikw, **(rkw or {}))
    return G(hips_off=hips_off, hips_rot=hips_rot, spine=sp, chest=ch, head=hd, right=ra, left=left, legs=legs, base=base)
def G(hips_off=None, hips_rot=None, spine=None, chest=None, head=None, right=None, left=None, legs=None, base=None):
    b = copyspec(base)
    if hips_off is not None: b["hips_off"] = tuple(hips_off)
    if hips_rot is not None: b["hips_rot"] = tuple(hips_rot)
    if spine is not None: b["spine"] = tuple(spine)
    if chest is not None: b["chest"] = tuple(chest)
    if head is not None: b["head"] = tuple(head)
    if right is not None: b["arms"]["Right"] = right
    if left is not None: b["arms"]["Left"] = left
    if legs is not None: b["legs"] = legs
    return b
_RB = body(READY_HIPS[0], READY_HIPS[1], (0, 0, 0), (0, 0, 0), (0, 0, 0), None, LA(24, 46, 102), IDLE_LEGS)
READY = mk(_RB, cyaw=-6, clean=4, **READY_W)
_rc = key_candidates(READY)[0]
READY["arms"]["Right"].update(kpron=R(_rc[1]), kflex=R(_rc[2]), kdev=R(_rc[3]), _fixed=1)

# Air base = FallLeap f0 exactly (right arm FK as in FallLeap, fingers on the knife)
_fl = copyspec(FALLLEAP0)
_flr = _fl["arms"]["Right"]
AIR0_FK = copyspec(_fl)
AIR0_FK["arms"]["Right"] = karm(W(-12, -50, 0.86), READY_W["pole"], READY_W["blade"], READY_W["edge"], ikw=0.0,
                                **{k: _flr.get(k, DEF.get(k, 0.0)) for k in ("abd", "swing", "elbow", "shrug", "sfwd", "wrist", "wrist_roll", "twist", "pron")})
def ik_match(fk_spec):
    """Same pose with the right arm expressed as IK (wrist in rest-chest space, elbow pole, blade/edge from the FK hand) so air clips
    interpolate in one space; returns the spec and the max bone-position mismatch (m) after the angle solve."""
    sp = copyspec(fk_spec); _, D, P = solve(copyspec(sp))
    Dc, Pc = D[SP], P[SP]
    a = sp["arms"]["Right"]
    wl = HEAD[SP] + Dc.inverted() @ (P[RH] - Pc)
    sh, el, wr = P[RU], P[RF], P[RH]; u = (wr - sh).normalized(); pole = (el - sh) - (el - sh).dot(u) * u
    a.update(ik=wl, ikw=1.0, pole=tuple(pole.normalized()), kblade=tuple(Dc.inverted() @ (D[RH] @ KB)), kedge=tuple(Dc.inverted() @ (D[RH] @ KE)),
             abd=R(30), swing=R(20), elbow=R(60), wrist=0.0, wrist_roll=0.0, twist=0.0, pron=0.0, shrug=a.get("shrug", 0.0), sfwd=a.get("sfwd", 0.0))
    a.update(kpron=0.0, kflex=0.0, kdev=0.0)
    _, D1, P1 = solve(world_spec(sp))
    q = D[RF] @ D1[RF].inverted(); axf = (P1[RH] - P1[RF]).normalized()
    pr = math.radians(swing_twist(q, axf))
    a.update(kpron=pr, kflex=fk_spec["arms"]["Right"].get("wrist", 0.0), kdev=0.0, _fixed=1)
    # wrist_roll of the FK spec (0 for FallLeap) is kept in the hook via a['wrist_roll']
    a["wrist_roll"] = fk_spec["arms"]["Right"].get("wrist_roll", 0.0)
    r = {"pron_deg": math.degrees(pr)}
    _, D2, P2 = solve(world_spec(sp))
    err = max((P2[b] - P[b]).length for b in P if b.startswith("CC_Base_R_") and ("Hand" in b or "Forearm" in b) and "Finger" not in b and not any(f in b for f in ("Index", "Mid", "Ring", "Pinky", "Thumb")))
    return sp, err, r
AIR0, AIR0_ERR, AIR0_R = ik_match(AIR0_FK)
def air_legs(r=(0, 0, 0), l=(0, 0, 0), pr=0.0, pl=0.0):
    lg = copyspec(_fl)["legs"]
    lg["Right"]["ankle"] = Vector(lg["Right"]["ankle"]) + Vector(r); lg["Right"]["pitch"] = lg["Right"]["pitch"] + R(pr)
    lg["Left"]["ankle"] = Vector(lg["Left"]["ankle"]) + Vector(l); lg["Left"]["pitch"] = lg["Left"]["pitch"] + R(pl)
    return lg

# beats: (frame_ground, frame_air, kwargs). Air: chest yaw x1.4, hips counter-yaw, legs counter-swing / tuck (per beat 'air' dict)
S1 = [  # forehand diagonal, right-high -> left-low; palm turns up through the hit (edge leads)
    (3, 4, dict(az=-70, el=30, r=0.62, pole=(-0.3, 0.4, -0.85), blade=(-0.3, 0.5, 0.8), edge=(0.3, -0.6, 0.7), cyaw=-26, clean=2, left=LA(30, 62, 78)),
        dict(hy=8, legs=((0.0, 0.06, 0.04), (0.0, -0.06, 0.02), 6, -6))),
    (5, 5, dict(az=-38, el=12, r=0.88, pole=(-0.9, 0.1, -0.4), blade=(-0.45, -0.6, 0.65), edge=(0.55, -0.3, -0.75), cyaw=-6, clean=5, left=LA(30, 45, 85)),
        dict(hy=3, legs=((0.0, 0.0, 0.05), (0.0, 0.0, 0.04), 0, 0))),
    (6, 6, dict(az=-8, el=-8, r=0.95, pole=(-0.6, 0.2, -0.8), blade=(-0.1, -0.95, 0.25), edge=(0.75, 0.0, -0.65), cyaw=8, clean=8, left=LA(32, 25, 90)),
        dict(hy=-3, legs=((0.0, -0.04, 0.06), (0.0, 0.06, 0.05), -4, 6))),
    (7, 7, dict(az=18, el=-22, r=0.95, pole=(-0.6, 0.2, -0.75), blade=(0.35, -0.9, -0.2), edge=(0.6, 0.35, -0.7), cyaw=22, clean=10, left=LA(35, 5, 92)),
        dict(hy=-7, legs=((0.0, -0.08, 0.06), (0.0, 0.10, 0.05), -6, 8))),
    (9, 8, dict(az=25, el=-24, r=0.95, pole=(-0.6, 0.2, -0.75), blade=(0.6, -0.55, -0.55), edge=(0.3, 0.6, -0.7), cyaw=28, clean=12, left=LA(36, -5, 90)),
        dict(hy=-9, legs=((0.0, -0.08, 0.05), (0.0, 0.10, 0.04), -6, 8))),
    (None, 11, dict(az=-30, el=-5, r=0.70, pole=(-0.9, 0.3, -0.3), blade=(-0.3, 0.3, 0.9), edge=(0.0, -1.0, 0.0), cyaw=-4, clean=4, left=LA(32, 45, 70)),
        dict(hy=-2, legs=((0.0, -0.03, 0.03), (0.0, 0.05, 0.02), -2, 3))),
]
S2 = [  # backhand, left -> right at chest height; palm down (edge leads)
    (None, 2, dict(az=-22, el=-28, r=0.80, pole=(-0.5, 0.2, -0.85), blade=(0.2, -0.6, 0.75), edge=(-0.8, -0.4, 0.3), cyaw=6, clean=3, left=LA(25, 20, 75)),
        dict(hy=-3, legs=((0.0, -0.02, 0.02), (0.0, 0.03, 0.02), -1, 2))),
    (4, 4, dict(az=46, el=6, r=0.68, pole=(-0.2, -0.7, -0.7), blade=(0.7, 0.35, 0.6), edge=(-0.6, -0.3, 0.2), cyaw=24, clean=2, left=LA(20, -10, 70)),
        dict(hy=-8, kw=dict(el=-4, r=0.74, cyaw=20), legs=((0.0, -0.06, 0.04), (0.0, 0.08, 0.03), -4, 6))),
    (6, 6, dict(az=28, el=4, r=0.86, pole=(-0.4, -0.2, -0.9), blade=(0.35, -0.9, 0.25), edge=(-0.95, -0.1, 0.0), cyaw=10, clean=5, left=LA(22, 0, 75)),
        dict(hy=-4, legs=((0.0, -0.03, 0.05), (0.0, 0.04, 0.04), -2, 3))),
    (7, 7, dict(az=-4, el=2, r=0.95, pole=(-0.4, 0.2, -0.9), blade=(0.0, -1.0, 0.1), edge=(-1.0, 0.1, 0.0), cyaw=-2, clean=7, left=LA(26, 20, 80)),
        dict(hy=1, legs=((0.0, 0.02, 0.06), (0.0, -0.02, 0.05), 2, -2))),
    (8, 8, dict(az=-38, el=2, r=0.95, pole=(-0.5, 0.4, -0.75), blade=(-0.5, -0.85, 0.05), edge=(-0.75, 0.6, 0.0), cyaw=-12, clean=8, left=LA(30, 40, 85)),
        dict(hy=5, legs=((0.0, 0.06, 0.06), (0.0, -0.06, 0.05), 5, -5))),
    (10, 10, dict(az=-68, el=6, r=0.86, pole=(-0.6, 0.5, -0.6), blade=(-0.85, -0.35, 0.3), edge=(-0.4, 0.9, 0.0), cyaw=-18, clean=8, left=LA(32, 55, 85)),
        dict(hy=7, legs=((0.0, 0.08, 0.05), (0.0, -0.08, 0.04), 6, -6))),
]
S3 = [  # finisher: overhead downward chop with an upper-body lunge (hips stay; spine/chest fold forward up to 30 deg)
    (5, 4, dict(az=-28, el=62, r=0.62, pole=(-0.9, 0.3, 0.4), blade=(-0.1, 0.55, 0.83), edge=(0.0, -0.6, 0.8), cyaw=-10, clean=-8, left=LA(15, 80, 25)),
        dict(hy=4, legs=((0.0, 0.10, 0.08), (0.0, -0.10, 0.10), 6, -10))),
    (7, 6, dict(az=-22, el=74, r=0.64, pole=(-0.9, 0.3, 0.5), blade=(-0.05, 0.8, 0.6), edge=(0.0, -0.3, 0.95), cyaw=-12, clean=-10, left=LA(15, 88, 20)),
        dict(hy=5, legs=((0.0, 0.12, 0.10), (0.0, -0.12, 0.12), 8, -12))),
    (9, 8, dict(az=-8, el=38, r=0.92, pole=(-0.8, 0.2, -0.2), blade=(0.0, -0.35, 0.94), edge=(0.0, -0.95, -0.3), cyaw=-6, clean=6, left=LA(25, 40, 50),
                hips_off=(0.0, 0.01, -0.05), hips_rot=(R(-5), R(6), 0)),
        dict(hy=2, legs=((0.0, 0.02, 0.12), (0.0, -0.18, 0.14), 8, 0))),
    (10, 9, dict(az=-2, el=2, r=0.95, pole=(-0.6, 0.3, -0.7), blade=(0.0, -0.95, 0.3), edge=(0.0, 0.3, -0.95), cyaw=-2, clean=18, left=LA(30, 5, 60),
                 hips_off=(0.0, 0.015, -0.06), hips_rot=(R(-5), R(8), 0)),
        dict(hy=0, kw=dict(el=14, clean=14), legs=((0.0, 0.04, 0.16), (0.0, -0.24, 0.18), 10, 5))),
    (11, 10, dict(az=-3, el=-26, r=0.95, pole=(-0.5, 0.4, -0.75), blade=(0.0, -0.85, -0.5), edge=(0.0, 0.65, -0.75), cyaw=0, clean=26, left=LA(32, -10, 62),
                  hips_off=(0.0, 0.015, -0.065), hips_rot=(R(-5), R(9), 0)),
        dict(hy=0, kw=dict(el=2, clean=18, blade=(0.0, -0.95, 0.2), edge=(0.0, 0.2, -1.0)), legs=((0.0, 0.05, 0.16), (0.0, -0.22, 0.18), 10, 5))),
    (13, 12, dict(az=-10, el=-38, r=0.93, pole=(-0.5, 0.4, -0.75), blade=(0.05, -0.8, -0.6), edge=(0.0, 0.86, -0.5), cyaw=2, clean=28, left=LA(32, -12, 62),
                  hips_off=(0.0, 0.015, -0.065), hips_rot=(R(-5), R(9), 0)),
        dict(hy=0, kw=dict(el=-12, clean=18, blade=(0.0, -0.95, 0.1), edge=(0.0, 0.2, -1.0)), legs=((0.0, 0.05, 0.15), (0.0, -0.20, 0.17), 10, 5))),
]
def ground_keys(beats, n, rec):
    ks = [(0, READY)] + [(fg, mk(READY, **kw)) for fg, fa, kw, air in beats if fg is not None] + [(n, READY)]
    return ks, rec
def air_keys(beats, n, rec):
    ks = [(0, AIR0)]
    for fg, fa, kw, air in beats:
        kw = dict(kw); kw["cyaw"] = kw.get("cyaw", 0.0) * 1.4
        hr = kw.pop("hips_rot", None); ho = kw.pop("hips_off", None)
        base_hr = _fl["hips_rot"]
        kw["hips_rot"] = (base_hr[0] + R(air.get("hy", 0.0)), (hr[1] if hr else base_hr[1]) + R(4) * (1 if kw.get("clean", 0) > 10 else 0), base_hr[2])
        kw["hips_off"] = tuple(_fl["hips_off"])
        kw["clean"] = kw.get("clean", 0.0) * (1.25 if kw.get("clean", 0.0) > 0 else 1.0) + 6      # FallLeap chest already leans
        r_, l_, pr, pl = air["legs"]; kw["legs"] = air_legs(r_, l_, pr, pl)
        kw["head"] = (R(kw["cyaw"]) * 0.15, R(-4), 0)
        kw["el"] = kw["el"] + air.get("del_", 0.0)
        ov = dict(air.get("kw", {}))
        if "clean" in ov: ov["clean"] = ov["clean"] + 6
        kw.update(ov)
        ks.append((fa, mk(AIR0, **kw)))
    ks.append((n, AIR0))
    ks.sort(key=lambda k: k[0])
    return ks, rec

# ---------------- clips ----------------
CLIPS = {}
def reg(name, frames, keys_fn, kind):
    CLIPS[name] = dict(frames=frames, keys_fn=keys_fn, kind=kind)
reg("KnifeGrip", 15, None, "grip")
reg("KnifeSlash1", 14, lambda: ground_keys(S1, 14, 9), "ground")
reg("KnifeSlash2", 14, lambda: ground_keys(S2, 14, 10), "ground")
reg("KnifeSlash3", 20, lambda: ground_keys(S3, 20, 13), "ground")
reg("KnifeAirSlash1", 14, lambda: air_keys(S1, 14, 8), "air")
reg("KnifeAirSlash2", 14, lambda: air_keys(S2, 14, 10), "air")
reg("KnifeAirSlash3", 18, lambda: air_keys(S3, 18, 12), "air")

def resolve_keys(keys):
    cands = []
    for f, sp in keys:
        a = sp["arms"]["Right"]
        if a.get("_fixed"):
            cands.append([(0.0, math.degrees(a["kpron"]), math.degrees(a["kflex"]), math.degrees(a["kdev"]), 0.0, 0.0)])
        else:
            cands.append(key_candidates(sp))
    # Viterbi over keys
    best = [[(c[0], -1) for c in cands[0]]]
    for i in range(1, len(keys)):
        df = max(1, keys[i][0] - keys[i - 1][0]); row = []
        for c in cands[i]:
            bc, bj = 9e18, -1
            for j, p in enumerate(cands[i - 1]):
                rate = (abs(wrapdeg(c[1] - p[1])) + abs(c[2] - p[2]) + 1.5 * abs(c[3] - p[3])) / df
                v = best[i - 1][j][0] + RATE_W * rate
                if v < bc: bc, bj = v, j
            row.append((bc + c[0], bj))
        best.append(row)
    j = min(range(len(best[-1])), key=lambda k: best[-1][k][0]); pick = [None] * len(keys)
    for i in range(len(keys) - 1, -1, -1):
        pick[i] = cands[i][j]; j = best[i][j][1]
    out = []; rep = []
    for (f, sp), c in zip(keys, pick):
        s2 = copyspec(sp); a = s2["arms"]["Right"]
        a.update(kpron=R(c[1]), kflex=R(c[2]), kdev=R(c[3]))
        out.append((f, s2))
        rep.append({"f": f, "err_deg": round(c[4], 1), "pron": c[1], "flex": c[2], "dev": c[3], "fore_twist": round(c[5], 1)})
    return out, rep

def frame_spec(rkeys, f):
    return world_spec(interp(rkeys, f))

L_RING_SPREAD_FIX = float(os.environ.get('CSA_LRING', '-1.5'))  # deg about the left palm normal
def build(name):
    c = CLIPS[name]; n = c["frames"]
    keys, rec = c["keys_fn"]() if c["kind"] != "grip" else (None, None)
    aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = {"arm": 0.0, "leg": 0.0}; rep = {"keys": None, "clamped_m": 0.0, "fore_twist": [], "up_twist": [], "kdev": [], "kflex": [], "kpron": []}
    rkeys = None
    if keys is not None:
        rkeys, rep["keys"] = resolve_keys(keys)
    for f in range(0, n + 1):
        if c["kind"] == "grip":
            pose = {}
            for b in B:
                pose[b.name] = (Quaternion(), Vector() if b.name == HIP else None)
            Dg = {RH: Quaternion()}
            for fn in FINGERS + ("Thumb",):
                for i in (1, 2, 3):
                    bn = S("Right", "%s%d" % (fn, i)); Dg[bn] = Dg[PARENT[bn]] @ GRIP_LOCAL[bn]
                    Q = Dg[PARENT[bn]].inverted() @ Dg[bn]
                    pose[bn] = ((RR[bn].inverted() @ Q @ RR[bn]).normalized(), None)
        else:
            spec = frame_spec(rkeys, f)
            pose, D, P = solve(spec)
            rep["clamped_m"] = max(rep["clamped_m"], spec.get("_clamped", 0.0))
            for k in ("fore_twist", "up_twist"): rep[k].append(round(spec.get("_" + k, 0.0), 1))
            a = spec["arms"]["Right"]
            for k in ("kdev", "kflex", "kpron"): rep[k].append(round(math.degrees(a.get(k, 0.0)), 1))
            for k, v in spec["_over"].items():
                kk = "arm" if k.endswith("Arm") else "leg"; over[kk] = max(over[kk], v)
            # Inherited left hand (Idle/FallLeap fingers) reads Left Ring Spread ~1.05 in Unity (+-7.5 deg muscle): close it by a fixed
            # spread offset about the left palm normal so every finger muscle stays inside -1..1 (measured in Unity, see JAM-033 handoff).
            lr = S("Left", "Ring1"); q0, l0 = pose[lr]
            pose[lr] = ((q0 @ qa(RR[lr].inverted() @ HAND["Left"]["n"], R(L_RING_SPREAD_FIX))).normalized(), l0)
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
    loop = c["kind"] == "grip"
    try: act.use_cyclic = loop
    except Exception: pass
    act["jam019_loop"] = int(loop); act["jam019_frames"] = n
    act["jam033_recovery_key"] = rec if rec is not None else -1
    act["jam033_wind_key"] = keys[1][0] if keys is not None else 0
    rep["overreach_m"] = {k: round(v, 4) for k, v in over.items()}
    return act, rep

# ---------------- placeholder knife object (bone-parented to CC_Base_R_Hand, review only; never exported) ----------------
def knife_object():
    nm = "CSA_KnifePlaceholder"
    ob = bpy.data.objects.get(nm)
    if ob: bpy.data.objects.remove(ob, do_unlink=True)
    me = bpy.data.meshes.get(nm) or bpy.data.meshes.new(nm)
    import bmesh
    bm = bmesh.new()
    def boxv(cx, cy, cz, sx, sy, sz):
        r = bmesh.ops.create_cube(bm, size=1.0)
        for v in r["verts"]: v.co = Vector((v.co.x * sx + cx, v.co.y * sy + cy, v.co.z * sz + cz))
    hl = KN_HANDLE; boxv(0, (KN_POMMEL + KN_GUARD) / 2, 0, 0.026, hl, 0.030)                  # handle (round 3 cm, drawn as a box)
    boxv(0, KN_GUARD + 0.004, 0, 0.014, 0.008, 0.056)                                       # guard
    boxv(0, KN_GUARD + 0.008 + (KN_BLADE - 0.008) / 2 - 0.03 / 2, 0, 0.005, KN_BLADE - 0.008 - 0.03, 0.030)   # blade body
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=4, radius1=0.021, radius2=0.0, depth=0.03)        # tip
    for v in r["verts"]:
        co = Vector((v.co.x, v.co.y, v.co.z)); v.co = Vector((co.x * 0.25, KN_TIP - 0.015 + co.z, co.y))
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(nm, me); bpy.context.scene.collection.objects.link(ob)
    ob.parent = arm; ob.parent_type = "BONE"; ob.parent_bone = RH
    pb = arm.pose.bones[RH]; bone = arm.data.bones[RH]
    Mb = bone.matrix_local @ Matrix.Translation((0, bone.length, 0))
    ob.matrix_parent_inverse = Matrix.Identity(4)
    ob.matrix_basis = Mb.inverted() @ K_REST
    ob.color = (0.15, 0.15, 0.18, 1); ob.hide_render = False
    ob["jam033"] = "placeholder knife: handle %.3f m, blade %.3f m; socket = K_REST" % (KN_HANDLE, KN_BLADE)
    return ob

# ---------------- metrics ----------------
def _mask(keys): return np.array([any(k in d for k in keys) for d in DOM])
RARMV = _mask(("R_Forearm", "R_Hand", "R_Thumb", "R_Index", "R_Mid", "R_Ring", "R_Pinky", "R_Elbow", "R_Upperarm"))
LARMV = _mask(("L_Forearm", "L_Hand", "L_Thumb", "L_Index", "L_Mid", "L_Ring", "L_Pinky", "L_Elbow", "L_Upperarm"))
ARMS_ = _mask(("Forearm", "Hand", "Thumb", "Index", "Mid1", "Mid2", "Mid3", "Ring", "Pinky", "Elbow", "UpperarmTwist02"))
HEADR = (_mask(("Head", "Facial", "Jaw", "Eye", "Neck", "Tongue", "Teeth")) | HAT) & ~ARMS_
TORSOR = _mask(("Hip", "Pelvis", "Waist", "Spine", "Ribs", "Breast", "Clavicle")) & ~HEADR & ~ARMS_
LEGR = _mask(("Thigh", "Calf", "Knee", "Foot", "Toe")) & ~ARMS_
def _kd(V):
    kd = kdtree.KDTree(len(V))
    for i, p in enumerate(V): kd.insert(p, i)
    kd.balance(); return kd
def eval_normals():
    dg = bpy.context.evaluated_depsgraph_get(); me = mesh.evaluated_get(dg).data
    Nn = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("normal", Nn); return Nn.reshape(-1, 3)
def pen(Pts, P, Nn, mask, rad=0.05):
    """(max depth inside region, min distance to region) for points Pts against mesh region `mask` (nearest-vertex normal test)."""
    V = P[mask]; NV = Nn[mask]; kd = _kd(V); dep = -1.0; dmin = 9.0
    for p in Pts:
        co, i, d = kd.find(Vector(p))
        dmin = min(dmin, d)
        if d < rad:
            s = -float(np.dot(np.array(p) - np.array(co), NV[i]))
            if s > dep: dep = s
    return dep, dmin
KN_PTS_L = []
for t in np.linspace(KN_POMMEL, KN_TIP, 30):
    for dz in ((-0.014, 0.0, 0.014) if t > KN_GUARD else (0.0,)):
        KN_PTS_L.append(Vector((0.0, t, dz)))
def knife_world_pts():
    pb = arm.pose.bones[RH]; bone = arm.data.bones[RH]
    M = arm.matrix_world @ pb.matrix @ bone.matrix_local.inverted() @ K_REST
    return M, [M @ p for p in KN_PTS_L]

def metrics(act, name):
    sc = bpy.context.scene; arm.animation_data.action = act; n = int(act["jam019_frames"])
    rows = []; Ps = []; tips = []; hips = []; ank = {"Left": [], "Right": []}; knees = {"Left": [], "Right": []}; legq = []
    for f in range(n + 1):
        sc.frame_set(f); vl.update(); P = eval_mesh_world(); Ps.append(P); Nn = eval_normals()
        M, kp = knife_world_pts(); tip = M @ Vector((0, KN_TIP, 0)); tips.append(tip)
        hips.append(arm.matrix_world @ arm.pose.bones[HIP].head)
        for sd in ("Left", "Right"):
            ank[sd].append(arm.pose.bones[S(sd, "Foot")].head.copy()); knees[sd].append(arm.pose.bones[S(sd, "Calf")].head.copy())
        legq.append({bn: arm.pose.bones[bn].matrix.to_quaternion() for bn in [S(sd, p) for sd in ("Left", "Right") for p in ("Thigh", "Calf", "Foot")]})
        kh, kdh = pen(kp, P, Nn, HEADR); kt, kdt = pen(kp, P, Nn, TORSOR); kl, kdl = pen(kp, P, Nn, LEGR); klarm, kdla = pen(kp, P, Nn, LARMV, 0.03)
        # arms vs body/head
        ab, _ = pen(P[ARMS_ & ~_mask(("UpperarmTwist02",))][::3], P, Nn, TORSOR, 0.04)
        ah, adh = pen(P[ARMS_][::3], P, Nn, HEADR, 0.03)
        rows.append({"f": f, "tip": [round(x, 3) for x in tip], "knife_head_cm": round(kh * 100, 2), "knife_head_clear_cm": round(kdh * 100, 1),
                     "knife_torso_cm": round(kt * 100, 2), "knife_torso_clear_cm": round(kdt * 100, 1), "knife_leg_cm": round(kl * 100, 2), "knife_larm_cm": round(klarm * 100, 2),
                     "arm_body_cm": round(ab * 100, 2), "arm_head_cm": round(ah * 100, 2), "arm_head_clear_cm": round(adh * 100, 1)})
    spd = []
    for f in range(n + 1):
        a = tips[max(0, f - 1)]; b = tips[min(n, f + 1)]; dt = (min(n, f + 1) - max(0, f - 1)) / FPS
        spd.append((b - a).length / dt)
    for f, r in enumerate(rows):
        r["tip_speed"] = round(spd[f], 2); r["tip_fwd"] = round(-(tips[f].y - hips[0].y), 3)
    vmax = max(spd); fmax = spd.index(vmax)
    f_w = int(act.get("jam033_wind_key", 0))
    vmax = max(spd[f_w:]); fmax = f_w + spd[f_w:].index(vmax)
    f_r = int(act.get("jam033_recovery_key", n)); f_r = n if f_r < 0 else f_r
    vmax = max(spd[f_w:f_r + 1]); fmax = f_w + spd[f_w:f_r + 1].index(vmax)
    hit = [f for f in range(f_w, f_r + 1) if spd[f] >= 0.5 * vmax and rows[f]["tip_fwd"] > 0.2]
    # contiguous window around the peak
    lo = fmax; hi = fmax
    while lo - 1 in hit: lo -= 1
    while hi + 1 in hit: hi += 1
    step = [float(np.linalg.norm(Ps[f + 1] - Ps[f], axis=1).max()) for f in range(n)]
    acc = [float(np.abs(Ps[f + 1] - 2 * Ps[f] + Ps[f - 1]).max()) for f in range(1, n)]
    legstep = 0.0; legwho = ""
    for f in range(n):
        for bn, q in legq[f].items():
            d = math.degrees(q.rotation_difference(legq[f + 1][bn]).angle)
            if d > legstep: legstep, legwho = d, "%s@f%d" % (bn, f + 1)
    kstep = max((knees[sd][f + 1] - knees[sd][f]).length for sd in ("Left", "Right") for f in range(n))
    feet = max((ank[sd][f] - ank[sd][0]).length for sd in ("Left", "Right") for f in range(n + 1))
    hipxy = max(math.hypot(h.x - hips[0].x, h.y - hips[0].y) for h in hips); hipz = max(abs(h.z - hips[0].z) for h in hips)
    out = {"frames": n, "len_s": round(n / FPS, 4), "tip_speed_max": round(vmax, 2), "tip_speed_max_f": fmax, "hit": [lo, hi],
           "combo_open_f": hi + 1, "recovery_f": int(act.get("jam033_recovery_key", -1)),
           "knife_head_cm": max(r["knife_head_cm"] for r in rows), "knife_head_clear_cm": min(r["knife_head_clear_cm"] for r in rows),
           "knife_torso_cm": max(r["knife_torso_cm"] for r in rows), "knife_torso_clear_cm": min(r["knife_torso_clear_cm"] for r in rows),
           "knife_leg_cm": max(r["knife_leg_cm"] for r in rows), "knife_larm_cm": max(r["knife_larm_cm"] for r in rows),
           "arm_body_cm": max(r["arm_body_cm"] for r in rows), "arm_body_f": max(rows, key=lambda r: r["arm_body_cm"])["f"],
           "arm_head_cm": max(r["arm_head_cm"] for r in rows), "arm_head_clear_cm": min(r["arm_head_clear_cm"] for r in rows),
           "max_vertex_step_m": round(max(step), 3), "max_vertex_accel_mm": round(max(acc) * 1000, 1) if acc else 0,
           "leg_bone_step_deg": round(legstep, 2), "leg_bone_step_who": legwho, "knee_step_m": round(kstep, 4), "feet_drift_m": round(feet, 4),
           "hip_xy_travel_m": round(hipxy, 4), "hip_z_range_m": round(hipz, 4),
           "seam_mm": round(float(np.abs(Ps[n] - Ps[0]).max()) * 1000, 3)}
    out["rows"] = rows
    return out

def ref_pose_diff(act, ref_name, f_mine, f_ref, bones=None):
    """Max bone-head position difference (mm) between two actions' frames (excluding R fingers if asked)."""
    sc = bpy.context.scene
    arm.animation_data.action = act; sc.frame_set(f_mine); vl.update(); A = {b.name: b.head.copy() for b in arm.pose.bones}
    arm.animation_data.action = bpy.data.actions[ref_name]; sc.frame_set(f_ref); vl.update(); Bp = {b.name: b.head.copy() for b in arm.pose.bones}
    arm.animation_data.action = act
    names = [n for n in A if (bones is None or bones(n))]
    w = max(names, key=lambda n: (A[n] - Bp[n]).length)
    return round((A[w] - Bp[w]).length * 1000, 2), w

if __name__ == "__main__" or True:
    only = [a for a in ARGS if not a.startswith("--") and a in CLIPS]
    names = only or list(CLIPS)
    REP = {"air0_match": {"err_m": round(AIR0_ERR, 5)}, "knife": {"guard": round(KN_GUARD, 4), "pommel": round(KN_POMMEL, 4), "tip": round(KN_TIP, 4), "shift": round(KN_SHIFT, 4),
                     "G_rest": [round(x, 5) for x in KG], "blade_rest": [round(x, 5) for x in KB], "knuckle_rest": [round(x, 5) for x in KE], "grip": GRIP_REP}}
    for nm in names:
        act, rep = build(nm); REP[nm] = rep
    kob = knife_object()
    M = {}
    if _opt("--metrics"):
        for nm in names:
            m = metrics(bpy.data.actions["CanopyScout_" + nm], nm); M[nm] = m
            REP[nm]["metrics"] = {k: v for k, v in m.items() if k != "rows"}
        json.dump(M, open(_opt("--metrics"), "w"), indent=1, default=str)
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    bpy.context.scene["jam033_knife_rest"] = [list(r) for r in K_REST]
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py", "csa_knife.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if _opt("--saveas"): bpy.ops.wm.save_as_mainfile(filepath=_opt("--saveas"), copy=True)
    elif "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REP, default=str))
