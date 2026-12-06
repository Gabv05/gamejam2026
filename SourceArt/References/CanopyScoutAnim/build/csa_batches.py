# JAM-019 Batches 2-4 on the Canopy Scout rig (same solver/conventions as Batch 1 and JAM-022).
# Batch 2: JumpStart 12f, JumpLeap 12f (from Run phase 0.06), Fall 24f loop, FallLeap 24f loop, Land 9f (ends in Idle). In place.
# Batch 3: LedgeGrab 8f, LedgeHang 60f loop, LedgeShimmyLeft/Right 15f loop (0.32 m per hand per cycle), ClimbUp 42f (root +2.15 up, 0.55 fwd), LedgeDrop 9f.
# Batch 4: Vault 25f (root 2.40 m forward, same hip height at both ends), starts at Run phase 0.
# Contracts measured from Assets/_Game/Art/Animations/Adventurer_*.fbx (2026-12-05). Ledge geometry = PlayerLedgeClimb defaults:
# wall face 0.17 m in front of the root (Blender y = -0.17), ledge top 1.80 m above the soles (hangHeight).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_batches.py -- Clip [Clip ...] [--nosave]
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_rope.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
from mathutils import Vector, Quaternion
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

def arms2(abd, swl, swr, el, er, shrug=0.0, abdr=None, wrist=0.0, **kw):
    return {"Left": armp(abd, swl, el, shrug=shrug, wrist=wrist, **kw),
            "Right": armp(abd if abdr is None else abdr, swr, er, shrug=shrug, wrist=wrist, **kw)}
AZ = -0.05   # Adventurer ankle height 0.105 -> Scout 0.054
def av(x, y, z): return Vector((x, y, z + AZ))

# ================= Batch 2: air =================
def fall_spec(p):
    s = math.sin(2 * math.pi * p); c = math.cos(2 * math.pi * p)
    return {
        "hips_off": (0.01 * s, 0.0, 0.0), "hips_rot": (R(3) * s, R(-4), R(2) * c),
        "spine": (R(-2) * s, R(-3), 0), "chest": (R(-2) * s, R(-4) + R(1.5) * c, R(1.5) * s), "head": (R(3) * s, R(-6), 0),
        # arms out to the sides, a little forward, elbows soft; hands stay below the head (abd <= 98 deg)
        "arms": {"Left": armp(R(90) + R(5) * s, R(18) + R(4) * c, R(30) + R(6) * s, shrug=R(5), wrist=R(-10), wrist_roll=R(10), curl=0.45),
                 "Right": armp(R(90) - R(5) * s, R(18) - R(4) * c, R(30) - R(6) * s, shrug=R(5), wrist=R(-10), wrist_roll=R(10), curl=0.45)},
        "legs": {"Left": {"ankle": av(0.12, -0.14 + 0.03 * s, 0.36 + 0.03 * c), "pitch": R(18), "toe_flat": False, "knee_out": 0.15},
                 "Right": {"ankle": av(-0.12, 0.10 - 0.03 * s, 0.24 - 0.03 * c), "pitch": R(32), "toe_flat": False, "knee_out": 0.15}},
    }
def fallleap_spec(p):
    s = math.sin(2 * math.pi * p); c = math.cos(2 * math.pi * p)
    return {
        "hips_off": (0.008 * s, 0.0, 0.0), "hips_rot": (R(-5) + R(2) * s, R(10), R(2) * c),
        "spine": (R(6) + R(1.5) * s, R(5), 0), "chest": (R(4), R(3) + R(1.5) * c, R(1) * s), "head": (0, R(-4), 0),
        "arms": {"Left": armp(R(30) + R(4) * s, R(62) + R(5) * c, R(48), shrug=R(4), wrist=R(-6), curl=0.45),
                 "Right": armp(R(52) - R(4) * s, R(-34) - R(5) * c, R(24), shrug=R(2), wrist=R(8), curl=0.45)},
        "legs": {"Right": {"ankle": av(-0.11, -0.36 - 0.02 * s, 0.40 + 0.02 * c), "pitch": R(8), "toe_flat": False, "knee_out": 0.08},
                 "Left": {"ankle": av(0.11, 0.44 + 0.02 * s, 0.42 - 0.02 * c), "pitch": R(45), "toe_flat": False, "knee_out": 0.08, "pole_z": -0.4}},
    }
FALL0 = None; FALLLEAP0 = None
def jump_keys():
    return [
        (0, IDLE0),
        # load: crouch, arms swing back
        (3, {"hips_off": (0, 0.01, -0.13), "hips_rot": (0, R(14), 0), "spine": (0, R(10), 0), "chest": (0, R(6), 0), "head": (0, R(-4), 0),
             "arms": arms2(R(16), R(-40), R(-40), R(26), R(26), wrist=R(10), abdr=R(22)),
             "legs": {"Left": planted(IDLE_X, 0.0), "Right": planted(-IDLE_X, 0.02)}}),
        # take-off: extend, arms swing forward and up (not out to the sides)
        (6, {"hips_off": (0, 0.0, 0.02), "hips_rot": (0, R(2), 0), "spine": (0, R(-3), 0), "chest": (0, R(-5), 0), "head": (0, R(-8), 0),
             "arms": arms2(R(22), R(128), R(128), R(24), R(24), shrug=R(10), wrist=R(-8)),
             "legs": {"Left": {"ankle": ankle_from_contact(IDLE_X, 0.03, R(50), 0.015), "pitch": R(50)},
                      "Right": {"ankle": ankle_from_contact(-IDLE_X, 0.05, R(50), 0.015), "pitch": R(50)}}}),
        # airborne: arms open out toward the Fall pose, knees come up
        (9, {"hips_off": (0, 0.0, 0.0), "hips_rot": (0, R(-2), 0), "spine": (0, R(2), 0), "chest": (0, R(-2), 0), "head": (0, R(-7), 0),
             "arms": arms2(R(62), R(70), R(70), R(28), R(28), shrug=R(7), wrist=R(-10)),
             "legs": {"Left": {"ankle": av(0.13, -0.16, 0.42), "pitch": R(15), "toe_flat": False, "knee_out": 0.2},
                      "Right": {"ankle": av(-0.13, -0.08, 0.36), "pitch": R(25), "toe_flat": False, "knee_out": 0.2}}}),
        (12, FALL0),
    ]
def jump_keys_rolled():
    """Insert ball-pivot keys between the crouch (f3) and take-off (f6) so the toes stay planted while the heels rise."""
    k = jump_keys(); d = dict(k)
    out = [k[0], k[1]]
    for f, pitch in ((4, R(14)), (5, R(32))):
        t = (f - 3) / 3.0; sp = lerp_spec(d[3], d[6], smooth(t))
        sp["legs"] = {"Left": planted(IDLE_X, 0.0, pitch), "Right": planted(-IDLE_X, 0.02, pitch)}
        out.append((f, sp))
    d6 = lerp_spec(d[6], d[6], 0.0); d6["legs"] = {"Left": planted(IDLE_X, 0.0, R(50)), "Right": planted(-IDLE_X, 0.02, R(50))}
    out.append((6, d6)); out += [x for x in k if x[0] > 6]
    return out
def land_keys():
    return [
        (0, {"hips_off": (0, 0.0, -0.01), "hips_rot": (0, R(2), 0), "spine": (0, R(-2), 0), "chest": (0, R(-3), 0), "head": (0, R(-6), 0),
             "arms": arms2(R(86), R(20), R(20), R(30), R(30), shrug=R(5), wrist=R(-8)),
             "legs": {"Left": planted(IDLE_X, 0.0, R(-6)), "Right": planted(-IDLE_X, 0.02, R(-6))}}),
        # absorb: deep knee bend, arms come forward and out for balance, right hand kept wide of the hip holster
        (3, {"hips_off": (0, 0.02, -0.20), "hips_rot": (0, R(16), 0), "spine": (0, R(10), 0), "chest": (0, R(6), 0), "head": (0, R(-10), 0),
             "arms": arms2(R(40), R(44), R(40), R(36), R(34), shrug=R(-2), wrist=R(6), abdr=R(50)),
             "legs": {"Left": planted(IDLE_X, 0.0), "Right": planted(-IDLE_X, 0.02)}}),
        (6, {"hips_off": (0, 0.01, -0.08), "hips_rot": (0, R(7), 0), "spine": (0, R(4), 0), "chest": (0, R(2), 0), "head": (0, R(-4), 0),
             "arms": arms2(R(22), R(16), R(14), R(28), R(28), wrist=R(8), abdr=R(30)),
             "legs": {"Left": planted(IDLE_X, 0.0), "Right": planted(-IDLE_X, 0.02)}}),
        (9, IDLE0),
    ]
def leap_keys():
    return [
        (0, loco_spec("Run", 0.06)),
        (5, {"hips_off": (0, 0.0, -0.05), "hips_rot": (R(-6), R(16), 0), "spine": (R(7), R(8), 0), "chest": (R(4), R(4), 0), "head": (0, R(-8), 0),
             "arms": {"Left": armp(R(22), R(55), R(62), wrist=R(-4)), "Right": armp(R(42), R(-42), R(30), wrist=R(10))},
             "legs": {"Left": {"ankle": ankle_from_contact(0.10, 0.30, R(48)), "pitch": R(48), "knee_out": 0.08},
                      "Right": {"ankle": av(-0.10, -0.30, 0.48), "pitch": R(10), "toe_flat": False, "knee_out": 0.08}}}),
        (12, FALLLEAP0),
    ]

# ================= Batch 3: ledge =================
WALL_Y, TOP_Z = -0.17, 1.80            # PlayerLedgeClimb: hangOffsetFromWall 0.17, hangHeight 1.8 (ledge top above the soles)
CLIP_HANG = 2.15                       # ClimbUp root rise contract; the code scales root Y by hangHeight / 2.15
COMP_K = 1.0 - TOP_Z / CLIP_HANG       # 0.163: clip-space rise of planted contacts that cancels the code's Y scaling
PALM_UP = 0.026                        # wrist bone above the palm skin (palm thickness, measured n_rng on the hand mesh)
PALM_FWD = 0.050                       # palm centre ahead of the wrist along the hand
def flat_D(side):
    sgn = 1 if side == "Left" else -1
    h, ac, n = _hand_axes(side)
    hw = Vector((-sgn * 0.25, -1.0, 0.0)).normalized(); nw = Vector((0, 0, -1))
    Ml = Matrix((h, n, h.cross(n))).transposed(); Mw = Matrix((hw, nw, hw.cross(nw))).transposed()
    return (Mw @ Ml.transposed()).to_quaternion(), h, n
FLAT = {sd: flat_D(sd) for sd in ("Left", "Right")}
def flat_wrist(side, palm):
    """Wrist target for a flat palm whose centre rests on `palm` (on the ledge top)."""
    q, h, n = FLAT[side]
    return Vector(palm) - q @ (h * PALM_FWD + n * PALM_UP)
PALM0 = {"Left": Vector((0.20, WALL_Y - 0.045, TOP_Z)), "Right": Vector((-0.20, WALL_Y - 0.045, TOP_Z))}
def ledge_arm(side, palm, ikw=1.0, hw=1.0, shrug=R(20), lift=0.0, open_=1.0, pole=None):
    sgn = 1 if side == "Left" else -1
    tgt = flat_wrist(side, Vector(palm) + Vector((0, 0, lift)))
    return armp(R(150), R(15), R(15), ik=tgt, ikw=ikw, pole=pole or (sgn * 0.8, 0.6, -0.2), hand_D=FLAT[side][0], hand_w=hw,
                shrug=shrug, grip=0.0, open=open_, thumb=0.2)
def reach_lift(sp, cap=0.97, it=5):
    """Raise the hanging body (hips and the hip-independent ankle targets) until both arms are within cap of full reach."""
    for _ in range(it):
        t = lerp_spec(sp, sp, 0.0); _, D, P = solve(t); worst = 0.0
        for sd in ("Left", "Right"):
            a = sp["arms"][sd]
            if a.get("ik") is None or a.get("ikw", 0) < 0.5: continue
            worst = max(worst, (Vector(a["ik"]) - P[S(sd, "Upperarm")]).length / (LA1 + LA2))
        if worst <= cap + 1e-4: break
        dz = (worst - cap) * (LA1 + LA2) * 1.1
        ho = sp["hips_off"]; sp["hips_off"] = (ho[0], ho[1], ho[2] + dz)
        for sd in ("Left", "Right"):
            sp["legs"][sd]["ankle"] = Vector(sp["legs"][sd]["ankle"]) + Vector((0, 0, dz))
    return sp
HANG_LIFT = [0.0]
def lhang_spec(p, palms=None):
    s = math.sin(2 * math.pi * p); c = math.cos(2 * math.pi * p); s2 = math.sin(4 * math.pi * p)
    palms = palms or PALM0
    return {
        "hips_off": (0.012 * s, 0.03, -0.02 + HANG_LIFT[0] + 0.004 * s2),
        "hips_rot": (R(2) * s, R(-4) + R(1.2) * c, R(-2) * s),
        "spine": (R(-1) * s, R(-3), R(1) * s), "chest": (0, R(-3), 0), "head": (R(3) * c, R(-12), 0), "head_rel": 0.0,
        "arms": {sd: ledge_arm(sd, palms[sd]) for sd in ("Left", "Right")},
        # legs hang almost straight under the hips (bent knees went into the wall), toes only slightly pointed
        "legs": {"Left": {"ankle": Vector((0.095, 0.075 + 0.02 * s, 0.075 + HANG_LIFT[0] + 0.01 * c)), "pitch": R(16), "toe_flat": False, "knee_out": 0.25},
                 "Right": {"ankle": Vector((-0.095, 0.075 - 0.02 * s, 0.075 + HANG_LIFT[0] - 0.01 * c)), "pitch": R(19), "toe_flat": False, "knee_out": 0.25}},
    }
LHANG0 = None
def fall_wall():
    """Fall pose next to a wall: Fall arms swept slightly back (not forward into the wall), legs under the body."""
    f = lerp_spec(FALL0, FALL0, 0.0)
    for sd in ("Left", "Right"): f["arms"][sd].update(swing=R(-12))
    f["legs"] = {"Left": {"ankle": Vector((0.11, 0.13, 0.11)), "pitch": R(22), "toe_flat": False, "knee_out": 0.4},
                 "Right": {"ankle": Vector((-0.11, 0.16, 0.08)), "pitch": R(26), "toe_flat": False, "knee_out": 0.4}}
    return f
def lgrab_keys():
    f0 = fall_wall()
    f4 = lerp_spec(LHANG0, LHANG0, 0.0)
    f4.update({"hips_off": (0, 0.03, -0.01), "head": (0, R(-16), 0)})
    f4["arms"] = {sd: ledge_arm(sd, PALM0[sd], ikw=0.75, hw=0.6, lift=0.09, shrug=R(14), open_=0.8) for sd in ("Left", "Right")}
    f4["legs"] = {"Left": {"ankle": Vector((0.10, 0.13, 0.10)), "pitch": R(22), "toe_flat": False, "knee_out": 0.4}, "Right": {"ankle": Vector((-0.10, 0.14, 0.08)), "pitch": R(25), "toe_flat": False, "knee_out": 0.4}}
    for sd in ("Left", "Right"): f0["arms"][sd].update(ik=flat_wrist(sd, PALM0[sd]), ikw=0.0, hand_D=FLAT[sd][0], hand_w=0.0, grip=0.0, open=0.5)
    return [(0, f0), (4, f4), (8, LHANG0)]
def ldrop_keys():
    f3 = lerp_spec(LHANG0, LHANG0, 0.0)
    f3.update({"hips_off": (0, 0.05, LHANG0["hips_off"][2] - 0.06), "hips_rot": (0, R(-6), 0), "head": (0, R(-10), 0)})
    for sd in ("Left", "Right"): f3["legs"][sd]["ankle"] = Vector(f3["legs"][sd]["ankle"]) + Vector((0, 0.04, -0.06))
    f3["arms"] = {sd: ledge_arm(sd, PALM0[sd], ikw=0.35, hw=0.4, lift=0.03, shrug=R(14), open_=0.7) for sd in ("Left", "Right")}
    f9 = fall_wall()
    for sd in ("Left", "Right"): f9["arms"][sd].update(ik=flat_wrist(sd, PALM0[sd]), ikw=0.0, hand_D=FLAT[sd][0], hand_w=0.0, grip=0.0, open=0.5)
    return [(0, LHANG0), (3, f3), (9, f9)]
# shimmy: 15 f (0.5 s), each hand travels 0.32 m per cycle (Adventurer contract); dir +1 = character's left (Blender +X)
SH_FRAMES, SH_STRIDE = 15, 0.32
def shimmy_hand(p, lead):
    s = SH_STRIDE
    x0, r0, r1 = (0.20, 0.05, 0.35) if lead else (-0.20, 0.55, 0.85)
    if p <= r0: return x0 - s * p, 0.0
    if p >= r1: return x0 + s * (1 - p), 0.0
    t = (p - r0) / (r1 - r0); xa, xb = x0 - s * r0, x0 + s * (1 - r1)
    return lerp(xa, xb, smooth(t)), math.sin(math.pi * t)
def shimmy_spec(p, d):
    p = p % 1.0
    s1 = math.sin(2 * math.pi * p); s2 = math.sin(4 * math.pi * p)
    lag = math.sin(2 * math.pi * p - 0.9) + math.sin(0.9)
    sp = lhang_spec(0.0)
    sp["hips_off"] = (d * 0.035 * s1, 0.03, -0.02 + HANG_LIFT[0] - 0.012 * (1 - math.cos(4 * math.pi * p)) / 2)
    hr = sp["hips_rot"]; sp["hips_rot"] = (hr[0] + d * R(3) * s1, hr[1], hr[2] - d * R(4) * s1)
    spn = sp["spine"]; sp["spine"] = (spn[0], spn[1], spn[2] + d * R(2) * s1)
    hd = sp["head"]; sp["head"] = (hd[0] + d * R(8) * (0.5 - 0.5 * math.cos(2 * math.pi * p)), hd[1], hd[2])
    for side, sgn in SIDES:
        x, lift = shimmy_hand(p, sgn == d)
        palm = Vector((d * x, PALM0[side].y, TOP_Z))
        sp["arms"][side] = ledge_arm(side, palm, lift=0.035 * lift, shrug=R(20) + R(5) * lift, open_=1.0 - 0.3 * lift)
        lg = sp["legs"][side]; an = Vector(lg["ankle"])
        lg["ankle"] = Vector((an.x - d * 0.05 * lag, an.y + 0.03 + 0.02 * s2, an.z - 0.01 + 0.02 * (1 - math.cos(2 * math.pi * p)) / 2))
    return reach_lift(sp)
# ClimbUp: hips travel (0, -0.55, +2.15) in Blender (= Unity +2.15 Y, +0.55 Z), Adventurer timing
CLIMB_N = 42
CLIMB_DZ = [(0, 0.0), (10, 0.50), (16, 0.98), (22, 1.50), (28, 1.86), (34, 2.02), (42, 2.15)]
CLIMB_DY = [(0, 0.0), (10, 0.0), (16, -0.03), (22, -0.15), (28, -0.38), (34, -0.50), (42, -0.55)]
def monotone(points, f):
    xs = [p[0] for p in points]; ys = [p[1] for p in points]
    if f <= xs[0]: return ys[0]
    if f >= xs[-1]: return ys[-1]
    n = len(xs); d = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(n - 1)]
    m = [d[0]] + [0.0 if d[i - 1] * d[i] <= 0 else (d[i - 1] + d[i]) / 2 for i in range(1, n - 1)] + [d[-1]]
    for i in range(n - 1):
        if d[i] == 0: m[i] = m[i + 1] = 0.0
        else:
            a, b = m[i] / d[i], m[i + 1] / d[i]; h = a * a + b * b
            if h > 9: t = 3 / math.sqrt(h); m[i] = t * a * d[i]; m[i + 1] = t * b * d[i]
    for i in range(n - 1):
        if xs[i] <= f <= xs[i + 1]:
            h = xs[i + 1] - xs[i]; t = (f - xs[i]) / h
            return ((2*t**3 - 3*t**2 + 1) * ys[i] + (t**3 - 2*t**2 + t) * h * m[i] + (-2*t**3 + 3*t**2) * ys[i + 1] + (t**3 - t**2) * h * m[i + 1])
def CLIMB_COMP(f): return COMP_K * monotone(CLIMB_DZ, f)
def TOPZ(f): return TOP_Z + CLIMB_COMP(f)
TOP_PALM = {"Left": Vector((0.21, -0.32, TOP_Z)), "Right": Vector((-0.21, -0.32, TOP_Z))}   # push-up palms further onto the top
def climb_end():
    b = Vector(LHANG0["hips_off"]); i = Vector(IDLE0["hips_off"])
    return shift(IDLE0, (b.x - i.x, b.y - 0.55 - i.y, b.z + CLIP_HANG - i.z))   # hips travel exactly (0, -0.55, +2.15)
def climb_keys():
    E = climb_end()
    def ca(sd, palm, ikw=1.0, shrug=R(4), pole=None, fk=None, open_=1.0):
        a = ledge_arm(sd, palm, ikw=ikw, shrug=shrug, pole=pole, open_=open_)
        if fk: a.update(abd=fk[0], swing=fk[1], elbow=fk[2])
        a["palm_xyz"] = Vector(palm); return a
    def ank(x, y, z): return Vector((x, y, z))
    return [
        (0, LHANG0),
        (10, {"hips_rot": (0, R(-2), 0), "spine": (0, R(2), 0), "chest": (0, R(0), 0), "head": (0, R(-12), 0),
              "arms": {sd: ca(sd, PALM0[sd]) for sd in ("Left", "Right")},
              "legs": {"Left": {"ankle": ank(0.13, 0.16, 0.65), "pitch": R(20), "toe_flat": False, "knee_out": 0.45},
                       "Right": {"ankle": ank(-0.13, 0.18, 0.57), "pitch": R(25), "toe_flat": False, "knee_out": 0.45}}}),
        (14, {"hips_rot": (0, R(2), 0), "spine": (0, R(4), 0), "chest": (0, R(2), 0), "head": (0, R(-6), 0),
              "arms": {sd: ca(sd, PALM0[sd] + Vector((0, -0.10, 0)), shrug=0.0, pole=(0, 1, 0.1)) for sd in ("Left", "Right")},
              "legs": {"Left": {"ankle": ank(0.13, 0.14, 1.00), "pitch": R(15), "toe_flat": False, "knee_out": 0.45},
                       "Right": {"ankle": ank(-0.13, 0.18, 0.85), "pitch": R(25), "toe_flat": False, "knee_out": 0.45}}}),
        (18, {"hips_rot": (0, R(26), 0), "spine": (0, R(12), 0), "chest": (0, R(8), 0), "head": (0, R(2), 0),
              "arms": {sd: ca(sd, TOP_PALM[sd], shrug=R(-6), pole=(0, 1, 0.2)) for sd in ("Left", "Right")},
              "legs": {"Left": {"ankle": ank(0.16, 0.24, 1.45), "pitch": R(10), "toe_flat": False, "knee_out": 1.4, "pole_z": 0.5},
                       "Right": {"ankle": ank(-0.13, 0.20, 1.25), "pitch": R(30), "toe_flat": False, "knee_out": 0.5}}}),
        (22, {"hips_rot": (0, R(32), 0), "spine": (0, R(12), 0), "chest": (0, R(7), 0), "head": (0, R(2), 0),
              "arms": {sd: ca(sd, TOP_PALM[sd], ikw=0.0, shrug=R(-6), pole=(0, 1, 0.2), fk=(R(48), R(45), R(40)), open_=0.8) for sd in ("Left", "Right")},
              "legs": {"Left": {"ankle": "TOP+0.06@0.13,-0.24", "pitch": R(15), "toe_flat": False, "knee_out": 0.6, "pole_z": 0.3},
                       "Right": {"ankle": ank(-0.13, 0.16, 1.66), "pitch": R(30), "toe_flat": False, "knee_out": 0.5}}}),
        (26, {"hips_rot": (0, R(30), 0), "spine": (0, R(12), 0), "chest": (0, R(6), 0), "head": (0, R(0), 0),
              "arms": {sd: ca(sd, TOP_PALM[sd], ikw=0.0, shrug=R(-4), pole=(0, 1, 0.2), fk=(R(46), R(48), R(40)), open_=0.7) for sd in ("Left", "Right")},
              "legs": {"Left": "PLANT@0.10,-0.55", "Right": {"ankle": ank(-0.12, 0.08, 1.98), "pitch": R(30), "toe_flat": False, "knee_out": 0.5}}}),
        (30, {"hips_rot": (0, R(24), 0), "spine": (0, R(10), 0), "chest": (0, R(4), 0), "head": (0, R(-2), 0),
              "arms": {sd: ca(sd, TOP_PALM[sd], ikw=0.0, shrug=0.0, pole=(0, 1, 0.2), fk=(R(16), R(35), R(40)), open_=0.6) for sd in ("Left", "Right")},
              "legs": {"Left": "PLANT@0.10,-0.55", "Right": {"ankle": "TOP+0.12@-0.12,-0.22", "pitch": R(20), "toe_flat": False, "knee_out": 0.15}}}),
        (34, {"hips_rot": (0, R(16), 0), "spine": (0, R(6), 0), "chest": (0, R(3), 0), "head": (0, R(-2), 0),
              "arms": arms2(R(14), R(22), R(22), R(34), R(34), wrist=R(8)),
              "legs": {"Left": "PLANT@0.10,-0.55", "Right": "PLANT@-0.10,-0.53"}}),
        (42, E),
    ]
def climb_keys_f20():
    k = climb_keys(); d = dict(k)
    a, b = dict(d[18]), dict(d[22]); la, lb = a.pop("legs"), b.pop("legs")
    f20 = lerp_spec(a, b, 0.5)
    f20["legs"] = {"Left": {"ankle": "TOP+0.17@0.15,-0.03", "pitch": R(40), "toe_flat": False, "knee_out": 1.0, "pole_z": 0.5},
                   "Right": lerp_spec(la["Right"], lb["Right"], 0.5)}
    a, b = dict(d[26]), dict(d[30]); la, lb = a.pop("legs"), b.pop("legs")
    f28 = lerp_spec(a, b, 0.5)
    f28["legs"] = {"Left": la["Left"], "Right": {"ankle": "TOP+0.18@-0.12,-0.03", "pitch": R(30), "toe_flat": False, "knee_out": 0.6, "pole_z": 0.4}}
    return sorted(k + [(20, f20), (28, f28)], key=lambda x: x[0])
def _resolve_leg(v, f):
    """Ledge-top contacts are stored symbolically and resolved per frame at the compensated top height TOPZ(f)."""
    if isinstance(v, str) and v.startswith("PLANT@"):
        x, y = map(float, v[6:].split(",")); return planted(x, y, 0.0, TOPZ(f) - SOLE_Z * 0 , yaw=0.0)
    if isinstance(v, dict) and isinstance(v.get("ankle"), str):
        hgt, xy = v["ankle"][4:].split("@"); x, y = map(float, xy.split(","))
        d = dict(v); d["ankle"] = Vector((x, y, TOPZ(f) + ANK_H + float(hgt))); return d
    return v
def _key_resolved(keys, f):
    # resolve symbolic legs at the key frames' own f for blending, then at f for planted contacts
    rk = []
    for kf, sp in keys:
        if isinstance(sp, dict) and "legs" in sp:
            sp = dict(sp); sp["legs"] = {sd: _resolve_leg(v, kf) for sd, v in sp["legs"].items()}
        rk.append((kf, sp))
    s = dict(keyed(rk, f))
    # planted feet / hands follow the compensated top exactly at f (not the blend of key heights)
    for (k0, a), (k1, b) in zip(keys, keys[1:]):
        if k0 <= f <= k1:
            for sd in ("Left", "Right"):
                la, lb = a.get("legs", {}).get(sd), b.get("legs", {}).get(sd)
                if isinstance(la, str) and la == lb: s["legs"][sd] = _resolve_leg(la, f)
            break
    for sd in ("Left", "Right"):
        a = s["arms"][sd]
        if a.get("palm_xyz") is not None and a.get("ik") is not None:
            pl = Vector(a["palm_xyz"]); pl.z = TOPZ(f); a["ik"] = flat_wrist(sd, pl)
    return s
def climb_spec(f):
    s = _key_resolved(KB["climb"], f)
    b = Vector(LHANG0["hips_off"])
    s["hips_off"] = (b.x, b.y + monotone(CLIMB_DY, f), b.z + monotone(CLIMB_DZ, f))
    return s


KB = {}
CLIPS_B = {
    "JumpStart": dict(frames=12, loop=False, fn=lambda f, n: keyed(KB["jump"], f)),
    "JumpLeap": dict(frames=12, loop=False, fn=lambda f, n: keyed(KB["leap"], f)),
    "Fall": dict(frames=24, loop=True, fn=lambda f, n: fall_spec(f / n)),
    "FallLeap": dict(frames=24, loop=True, fn=lambda f, n: fallleap_spec(f / n)),
    "Land": dict(frames=9, loop=False, fn=lambda f, n: keyed(KB["land"], f)),
    "LedgeGrab": dict(frames=8, loop=False, fn=lambda f, n: keyed(KB["lgrab"], f)),
    "LedgeHang": dict(frames=60, loop=True, fn=lambda f, n: lhang_spec(f / n)),
    "LedgeShimmyLeft": dict(frames=SH_FRAMES, loop=True, fn=lambda f, n: shimmy_spec(f / n, 1)),
    "LedgeShimmyRight": dict(frames=SH_FRAMES, loop=True, fn=lambda f, n: shimmy_spec(f / n, -1)),
    "ClimbUp": dict(frames=CLIMB_N, loop=False, fn=lambda f, n: climb_spec(f)),
    "LedgeDrop": dict(frames=9, loop=False, fn=lambda f, n: keyed(KB["ldrop"], f)),
}

def build_b(name):
    clip = CLIPS_B[name]; n = clip["frames"]; aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = {"arm": 0.0, "leg": 0.0}
    for f in range(0, n + 1):
        ff = 0 if (clip["loop"] and f == n) else f
        spec = clip["fn"](ff, n)
        pose, _, _ = solve(spec)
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
    return act, over

def prepare():
    global FALL0, FALLLEAP0
    K.POST_ARMS = finger_hook   # only arms that set "open"/"grip" get explicit fingers (Batch 3 flat hands); others keep the curl param
    tune_loco("Run")
    FALL0 = fall_spec(0.0); FALLLEAP0 = fallleap_spec(0.0)
    KB["jump"] = jump_keys_rolled(); KB["land"] = land_keys(); KB["leap"] = leap_keys()
    global LHANG0
    HANG_LIFT[0] = 0.0
    for _ in range(6):                      # hang lift: the whole 60 f hang stays within 96% reach
        worst = 0.0
        for f in range(0, 60, 5):
            sp = lhang_spec(f / 60.0); _, D, P = solve(sp)
            for sd in ("Left", "Right"): worst = max(worst, (Vector(sp["arms"][sd]["ik"]) - P[S(sd, "Upperarm")]).length / (LA1 + LA2))
        if worst <= 0.96: break
        HANG_LIFT[0] += (worst - 0.96) * (LA1 + LA2) * 1.1
    LHANG0 = lhang_spec(0.0); KB["lgrab"] = lgrab_keys(); KB["ldrop"] = ldrop_keys(); KB["climb"] = climb_keys_f20()

# ================= Batch 4: Vault (speed vault, ported from Adventurer_Vault timing and paths, measured 2026-12-05) =================
# Box (game vault obstacle as used for the review/metrics): top 0.90, near face y -0.95, far face y -1.45, half width 0.60.
# Left foot take-off f0-f4, left hand planted flat on the box top f5-f11, both legs swing over the right side, landing into Run phase 0.
BOX_TOP, BOX_NEAR, BOX_FAR, BOX_HALFW = 0.90, -0.95, -1.45, 0.60
VAULT_N, VAULT_DIST = 25, 2.40
# Adventurer per frame (its frames 1..26 -> ours 0..25), Blender axes: hips y/z and head (torso direction)
ADV_HY = [0, -.13, -.26, -.38, -.50, -.60, -.69, -.78, -.87, -.95, -1.04, -1.12, -1.21, -1.30, -1.39, -1.49, -1.58, -1.68, -1.77, -1.87, -1.96, -2.05, -2.14, -2.23, -2.31, -2.40]
ADV_HZ = [.83, .84, .86, .90, .93, .97, 1.02, 1.06, 1.10, 1.12, 1.14, 1.16, 1.17, 1.16, 1.14, 1.12, 1.09, 1.05, 1.00, .96, .92, .89, .87, .85, .83, .83]
ADV_HEAD = [(.03, -.12, 1.39), (.02, -.27, 1.40), (.02, -.46, 1.40), (.03, -.66, 1.40), (.05, -.83, 1.40), (.13, -.98, 1.38), (.22, -1.11, 1.34), (.28, -1.21, 1.31),
            (.33, -1.28, 1.31), (.34, -1.35, 1.35), (.35, -1.40, 1.40), (.34, -1.46, 1.46), (.31, -1.50, 1.55), (.25, -1.52, 1.63), (.20, -1.56, 1.66), (.15, -1.59, 1.67),
            (.10, -1.64, 1.66), (.08, -1.74, 1.62), (.06, -1.86, 1.57), (.04, -1.98, 1.52), (.03, -2.09, 1.48), (.02, -2.18, 1.46), (.02, -2.26, 1.43), (.02, -2.35, 1.41),
            (.03, -2.43, 1.40), (.03, -2.52, 1.39)]
VAULT_PALM = Vector((0.16, -1.06, BOX_TOP))
VZ_SCALE = [1.12]
VAULT_YAW = [(0, 0.0), (5, R(-6)), (9, R(-22)), (13, R(-24)), (17, R(-10)), (21, R(-3)), (25, 0.0)]
VAULT_ROLLX = [(0, 0.0), (6, 0.0), (9, 0.0), (25, 0.0)]
VK = {}
VAULT_KO = [(0, 0.08), (4, 0.2), (7, 0.0), (13, 0.0), (17, 0.2), (25, 0.08)]   # knees point up over the box (pole_z), sideways otherwise
VAULT_PZ = [(0, 0.0), (4, 0.4), (7, 1.5), (13, 1.5), (17, 0.4), (25, 0.0)]
VAULT_LEAN = 0.85   # fraction of the Adventurer torso tilt (it lies almost flat over the box)
def _torso_q(f):
    h = Vector((0.01, ADV_HY[f], ADV_HZ[f])); u = (Vector(ADV_HEAD[f]) - h).normalized()
    h0 = Vector((0.01, ADV_HY[0], ADV_HZ[0])); u0 = (Vector(ADV_HEAD[0]) - h0).normalized()
    return u0.rotation_difference(u)
def _vec_keys(keys, f):
    return Vector(tuple(keyed_val([(k, v[i]) for k, v in keys], f) for i in range(3)))
def vault_prepare():
    if VK: return
    r0 = loco_spec("Run", 0.0); cfg = loco_cfg("Run")
    VK["run0"] = r0; VK["end"] = shift(r0, (0, -VAULT_DIST, 0))
    hz = r0["hips_rot"]; VK["q0"] = qz(hz[0]) @ qx(hz[1]) @ qy(hz[2])
    yf = cfg["y_front"]; xl = r0["legs"]["Left"]["ankle"].x; xr = r0["legs"]["Right"]["ankle"].x
    VK["yf"] = yf; VK["xl"] = xl
    # ankle paths (Catmull-Rom through keys); left: planted f0-f4 (handled separately), then the adventurer's air path
    e = VK["end"]; el = e["legs"]
    VK["la"] = [(4, ankle_from_contact(xl, yf, R(50))), (6, Vector((-0.04, -0.50, 0.62))), (8, Vector((-0.30, -0.62, 1.12))),
                (10, Vector((-0.42, -0.92, 1.22))), (12, Vector((-0.44, -1.22, 1.20))), (14, Vector((-0.27, -1.50, 0.98))),
                (16, Vector((-0.08, -1.90, 0.62))), (19, Vector((0.02, -2.18, 0.40))), (22, Vector((0.06, -2.42, 0.22))), (25, Vector(el["Left"]["ankle"]))]
    ra0 = Vector(r0["legs"]["Right"]["ankle"])
    VK["ra"] = [(0, ra0), (3, Vector((-0.10, -0.42, 0.56))), (5, Vector((-0.17, -0.66, 0.80))), (7, Vector((-0.40, -0.80, 1.16))),
                (9, Vector((-0.56, -1.03, 1.24))), (11, Vector((-0.54, -1.33, 1.20))), (13, Vector((-0.40, -1.58, 1.04))),
                (15, Vector((-0.28, -1.70, 0.86))), (18, Vector((-0.17, -1.80, 0.68))), (21, Vector((-0.10, -1.98, 0.54))), (25, Vector(el["Right"]["ankle"]))]
    VK["lp"] = [(4, R(50)), (6, R(40)), (9, R(25)), (13, R(20)), (17, R(10)), (21, R(0)), (25, el["Left"]["pitch"])]
    VK["rp"] = [(0, r0["legs"]["Right"]["pitch"]), (4, R(20)), (9, R(25)), (14, R(20)), (19, R(25)), (25, el["Right"]["pitch"])]
    # arms (keyed, smoothstep): left reaches and plants flat on the box, right swings forward-up for balance
    tgt = flat_wrist("Left", VAULT_PALM)
    def L(abd, sw, el, ikw=0.0, hw=0.0, **kw):
        a = armp(abd, sw, el, ik=tgt, ikw=ikw, pole=(0.8, 0.5, -0.3), hand_D=FLAT["Left"][0], hand_w=hw, **kw); return a
    ra, la = r0["arms"]["Right"], r0["arms"]["Left"]
    tgt_hi = flat_wrist("Left", VAULT_PALM + Vector((0.0, 0.04, 0.13)))
    VK["larm"] = [(0, la), (3, L(R(30), R(70), R(25), wrist=R(-10))),
                  (4, dict(L(R(28), R(60), R(20), ikw=1.0, hw=0.8, curl=0.15), ik=tgt_hi)),
                  (5, L(R(25), R(45), R(15), ikw=1.0, hw=1.0, shrug=R(6), curl=0.12)),
                  (8, L(R(30), R(20), R(10), ikw=1.0, hw=1.0, shrug=R(14), curl=0.12)),
                  (10, dict(L(R(55), R(15), R(25), ikw=0.9, hw=0.4, wrist=R(-10), curl=0.2), ik=flat_wrist("Left", VAULT_PALM + Vector((0.12, -0.02, 0.26))))),
                  (14, L(R(70), R(10), R(30), wrist=R(-15))),
                  (18, L(R(55), R(10), R(35), wrist=R(-10))), (25, e["arms"]["Left"])]
    VK["rarm"] = [(0, ra), (3, armp(R(18), R(50), R(30), wrist=R(-5), curl=0.6)), (7, armp(R(28), R(80), R(25), curl=0.5)),
                  (11, armp(R(30), R(115), R(20), shrug=R(8), curl=0.45)), (15, armp(R(38), R(95), R(30), curl=0.45)),
                  (20, armp(R(30), R(55), R(45), curl=0.6)), (25, e["arms"]["Right"])]
    VK["body"] = [(0, {"spine": r0["spine"], "chest": r0["chest"], "head": r0["head"]}),
                  (4, {"spine": (0, R(6), 0), "chest": (0, R(4), 0), "head": (0, R(6), 0)}),
                  (9, {"spine": (R(6), R(6), R(-4)), "chest": (R(8), R(4), R(-6)), "head": (R(10), R(14), 0)}),
                  (14, {"spine": (R(4), R(2), 0), "chest": (R(4), R(0), 0), "head": (R(4), R(6), 0)}),
                  (19, {"spine": (0, R(4), 0), "chest": (0, R(2), 0), "head": (0, R(-2), 0)}),
                  (25, {"spine": e["spine"], "chest": e["chest"], "head": e["head"]})]
def vault_spec(f):
    vault_prepare()
    r0 = VK["run0"]; e = VK["end"]
    if f == 0: return lerp_spec(r0, r0, 0.0)
    if f >= VAULT_N: return lerp_spec(e, e, 0.0)
    b0 = Vector(r0["hips_off"])
    x = lerp(b0.x, Vector(e["hips_off"]).x, f / VAULT_N) * (1 - math.sin(math.pi * f / VAULT_N))
    hz = b0.z + (ADV_HZ[f] - ADV_HZ[0]) * VZ_SCALE[0]
    s = keyed(VK["body"], f)
    s["hips_off"] = (x, b0.y + ADV_HY[f], hz)
    yaw = keyed_val(VAULT_YAW, f)
    tq = Quaternion().slerp(_torso_q(f), VAULT_LEAN)
    s["hips_q"] = qz(yaw) @ tq @ VK["q0"]
    s["head_rel"] = 0.0
    s["arms"] = {"Left": keyed(VK["larm"], f), "Right": keyed(VK["rarm"], f)}
    if f <= 4:
        pl = keyed_val([(0, -R(8)), (1, 0.0), (2, 0.0), (3, R(25)), (4, R(50))], f)
        lft = dict(planted(VK["xl"], VK["yf"], pl), knee_out=0.08)
    else:
        lft = {"ankle": _vec_keys(VK["la"], f), "pitch": keyed_val(VK["lp"], f), "toe_flat": False, "knee_out": keyed_val(VAULT_KO, f), "pole_z": keyed_val(VAULT_PZ, f)}
    rgt = {"ankle": _vec_keys(VK["ra"], f), "pitch": keyed_val(VK["rp"], f), "toe_flat": False, "knee_out": keyed_val(VAULT_KO, f), "pole_z": keyed_val(VAULT_PZ, f)}
    s["legs"] = {"Left": lft, "Right": rgt}
    return s
CLIPS_B["Vault"] = dict(frames=VAULT_N, loop=False, fn=lambda f, n: vault_spec(f))

if __name__ == "__main__" or True:
    prepare()
    names = [a for a in ARGS if not a.startswith("-")]
    REP = {}
    for nm in names:
        act, over = build_b(nm)
        REP[nm] = {"frames": CLIPS_B[nm]["frames"], "loop": CLIPS_B[nm]["loop"], "overreach_m": {k: round(v, 4) for k, v in over.items()}}
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    print("RESULT " + json.dumps(REP, default=str))
