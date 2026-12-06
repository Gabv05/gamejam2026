# JAM-049: Canopy Scout hit reactions and deaths (30 fps, one-shot). Original procedural keyframes on the shared csa_solver (no mocap, no references).
#   HitFront / HitBack / HitLeft / HitRight : 14-15 f, start and end at CanopyScout_Idle f0, feet = Idle feet (planted, world space), upper-body dominant
#                                              (hips move <= 3 cm, so the clip also reads on the UpperBody mask or as an additive layer whose reference = f0).
#   HitHeavy  : 38 f knockback from the front; four stumble steps back, COM travels 1.20 m backward (+Y Blender = -Z Unity), ends in Idle f0 shifted.
#   DeathForward / DeathBackward : buckle and fall onto the front / back, end lying on the floor, last frames held identical (no loop).
# Conventions as csa_turn.py / csa_knife.py: Blender armature space forward -Y, left +X, up +Z; feet in WORLD space (planted = zero slide by construction);
# arms keep the Idle right-hand orientation in the hits (knife grip fingers come from the Animator's Grip layer, KnifeGrip).
# Floor: deaths are floor-solved per frame on the evaluated mesh (every vertex incl. hat/braid >= FLOOR; from the ground-contact frame on, lowest vertex = FLOOR).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_hit.py -- [Clip ...] [--nosave] [--metrics OUT.json] [--review DIR]
import bpy, sys, os, math, json
BUILD = "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build"
__file__ = BUILD + "/csa_knife.py"          # csa_knife resolves csa_knife_grip.json next to itself
exec(open(BUILD + "/csa_knife.py").read().rsplit('\nif __name__ == "__main__"', 1)[0])   # batches + solver + knife geometry (review/metrics only)
K.POST_ARMS = finger_hook                   # hits use Idle arms: no knife wrist hook
import numpy as np
from mathutils import Vector, Quaternion, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def _opt(k, d=None): return ARGS[ARGS.index(k) + 1] if k in ARGS else d

# ---- solver extension (local): per-leg knee pole lg["pole"] (armature space) and world foot rotation lg["foot_q"]; absent = shared behaviour ----
_ssrc = open(BUILD + "/csa_solver.py").read()
_fn = _ssrc[_ssrc.index("def solve(spec):"):_ssrc.index("# centre of mass from segment")]
for _old, _new in (('pole = Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0))).normalized()',
                    'pole = (Vector(lg["pole"]) if lg.get("pole") is not None else Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0)))).normalized()'),
                   ('Dfoot = qz(lg.get("yaw", 0.0)) @ qx(lg["pitch"])',
                    'Dfoot = Quaternion(lg["foot_q"]) if lg.get("foot_q") is not None else qz(lg.get("yaw", 0.0)) @ qx(lg["pitch"])')):
    assert _old in _fn, _old
    _fn = _fn.replace(_old, _new)
exec(_fn, K.__dict__)
solve = K.solve

JAW_OPEN = 0.8           # rest Jaw Close reads 1.029 on the avatar: open 0.8 deg (same as csa_turn)
FLOOR = SOLE_Z           # -0.002: the rest sole height every clip stands on
IDLE0 = idle_spec(0.0)
C0 = None

# ---------------- helpers ----------------
def P_(base, hips_off=(0, 0, 0), hips_rot=(0, 0, 0), spine=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 0), L=None, Rt=None, k=1.0):
    """Idle-relative pose: offsets in m, angles in degrees, scaled by k."""
    s = copyspec(base)
    s["hips_off"] = tuple(a + k * b for a, b in zip(s["hips_off"], hips_off))
    for key, v in (("hips_rot", hips_rot), ("spine", spine), ("chest", chest), ("head", head)):
        s[key] = tuple(a + k * R(b) for a, b in zip(s[key], v))
    for sd, d in (("Left", L or {}), ("Right", Rt or {})):
        a = s["arms"][sd]
        for kk, v in d.items(): a[kk] = a.get(kk, DEF.get(kk, 0.0)) + k * R(v)
    return s

def foot_ankle(x, y, yaw, pitch, z=0.0):
    """World ankle for a foot whose flat-reference ankle is (x, y); pitch > 0 = heel up about the ball, < 0 = toe up about the heel."""
    qy_ = qz(yaw); flat = Vector((x, y, ANK_H + z))
    off = BALL if pitch >= 0 else HEEL
    return flat + qy_ @ off - qy_ @ qx(pitch) @ off

FOOT0 = {sd: (Vector(IDLE0["legs"][sd]["ankle"]).x, Vector(IDLE0["legs"][sd]["ankle"]).y, IDLE0["legs"][sd].get("yaw", 0.0)) for sd in ("Left", "Right")}
FOOTV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
FOOT_OFF = {s: [Vector(v) for v in (RCO[FOOTV[s]] - np.array(HEAD[S(s, "Foot")]))[::2]] for s in ("Left", "Right")}
FOOT_MARGIN = 0.003   # rigid-boot estimate vs the skinned boot: keep 3 mm clearance
NOFEET = ~(FOOTV["Left"] | FOOTV["Right"])

# ---------------- hit reactions (feet = Idle feet in world space) ----------------
# k-scaled key poses: impact (peak ~f4), whip (head / arms lag, ~f7), recovery to Idle f0.
HITS = {
    # struck from the front: chest and head snap back, hips give 2.5 cm back, forearms come up
    "HitFront": dict(N=15, keys=[
        (2, dict(hips_off=(0, .012, -.008), hips_rot=(0, -2, 0), spine=(2, -7, 0), chest=(1, -4, 0), head=(-1, -13, 0),
                 L=dict(swing=8, elbow=12, abd=3, shrug=3), Rt=dict(swing=6, elbow=10, abd=2, shrug=3))),
        (4, dict(hips_off=(0, .025, -.02), hips_rot=(1, -4, 0), spine=(3, -12, 1), chest=(2, -7, 0), head=(-2, -27, 2),
                 L=dict(swing=16, elbow=28, abd=6, shrug=6, wrist=8), Rt=dict(swing=12, elbow=22, abd=4, shrug=5))),
        (7, dict(hips_off=(0, .02, -.022), hips_rot=(1, -2, 0), spine=(2, -7, 1), chest=(1, -4, 0), head=(-1, -5, 1),
                 L=dict(swing=13, elbow=24, abd=5, shrug=4, wrist=6), Rt=dict(swing=10, elbow=19, abd=3, shrug=3))),
        (10, dict(hips_off=(0, .008, -.01), hips_rot=(0, -1, 0), spine=(1, -3, 0), chest=(0, -1, 0), head=(0, -1, 0),
                  L=dict(swing=5, elbow=9, abd=2, shrug=1, wrist=2), Rt=dict(swing=4, elbow=7, abd=1, shrug=1)))]),
    # struck from behind: torso pitches forward, head whiplash (lags back, then whips forward), arms trail back then rebound
    "HitBack": dict(N=15, keys=[
        (2, dict(hips_off=(0, -.012, -.006), hips_rot=(0, 3, 0), spine=(0, 8, 0), chest=(0, 4, 0), head=(0, 3, 0),
                 L=dict(swing=-8, abd=5, elbow=4), Rt=dict(swing=-6, abd=4, elbow=4))),
        (4, dict(hips_off=(0, -.026, -.018), hips_rot=(-1, 5, 0), spine=(-2, 15, 0), chest=(-1, 8, 0), head=(0, 15, 0),
                 L=dict(swing=-15, abd=10, elbow=12, shrug=4), Rt=dict(swing=-11, abd=8, elbow=10, shrug=4))),
        (7, dict(hips_off=(0, -.02, -.02), hips_rot=(-1, 3, 0), spine=(-1, 9, 0), chest=(0, 5, 0), head=(0, 22, 0),
                 L=dict(swing=6, abd=6, elbow=16, shrug=2), Rt=dict(swing=5, abd=5, elbow=13, shrug=2))),
        (10, dict(hips_off=(0, -.008, -.01), hips_rot=(0, 1, 0), spine=(0, 3, 0), chest=(0, 1, 0), head=(0, 6, 0),
                  L=dict(swing=2, abd=2, elbow=5), Rt=dict(swing=2, abd=2, elbow=4)))]),
    # struck from her left (+X): body knocked toward her right (-X), torso bends away, left shoulder driven back (chest yaws left), head whips right
    "HitLeft": dict(N=14, keys=[
        (2, dict(hips_off=(-.012, 0, -.006), hips_rot=(2, 0, -2), spine=(3, 0, -6), chest=(3, 0, -4), head=(1, 0, -5),
                 L=dict(abd=-1, elbow=12, swing=6, shrug=4), Rt=dict(abd=7, swing=-2, elbow=4))),
        (4, dict(hips_off=(-.025, .005, -.018), hips_rot=(3, 0, -4), spine=(6, 3, -12), chest=(4, 1, -7), head=(5, -3, -30),
                 L=dict(abd=-2, elbow=26, swing=12, shrug=8, wrist=6), Rt=dict(abd=16, swing=-4, elbow=8, shrug=2))),
        (7, dict(hips_off=(-.02, .004, -.02), hips_rot=(2, 0, -2), spine=(3, 2, -7), chest=(2, 0, -4), head=(2, -2, -8),
                 L=dict(abd=-1, elbow=20, swing=9, shrug=5, wrist=4), Rt=dict(abd=11, swing=-3, elbow=6, shrug=1))),
        (10, dict(hips_off=(-.008, .002, -.01), hips_rot=(1, 0, -1), spine=(1, 1, -2), chest=(1, 0, -1), head=(1, 0, -2),
                  L=dict(elbow=7, swing=3, shrug=2, wrist=1), Rt=dict(abd=4, swing=-1, elbow=2)))]),
}
def _mirror(keys):
    out = []
    for f, d in keys:
        m = {}
        for kk in ("hips_off",): m[kk] = (-d[kk][0], d[kk][1], d[kk][2])
        for kk in ("hips_rot", "spine", "chest", "head"): m[kk] = (-d[kk][0], d[kk][1], -d[kk][2])
        # arms swap roles (struck side protects, far side flares) but the knife stays in the right hand: the right (struck) arm pulls in a little less
        m["Rt"] = {kk: v * (0.85 if kk in ("elbow", "swing") else 1.0) for kk, v in d["L"].items()}
        m["L"] = dict(d["Rt"])
        out.append((f, m))
    return out
HITS["HitRight"] = dict(N=14, keys=_mirror(HITS["HitLeft"]["keys"]))
for _h in HITS.values(): _h["impact"] = 2; _h["peak"] = 4

def hit_spec_keys(name):
    h = HITS[name]
    return [(0, copyspec(IDLE0))] + [(f, P_(IDLE0, **d)) for f, d in h["keys"]] + [(h["N"], copyspec(IDLE0))]

# ---------------- legs from world / pelvis-relative parameters ----------------
IDLE_REL = {}
def _idle_rel():
    Ph = HEAD[HIP] + Vector(IDLE0["hips_off"])
    for sd in ("Left", "Right"):
        IDLE_REL[sd] = tuple(Vector(IDLE0["legs"][sd]["ankle"]) - Ph)
_idle_rel()
def hips_frame(spec):
    hz = spec.get("hips_rot", (0, 0, 0))
    Dh = Quaternion(spec["hips_q"]) if spec.get("hips_q") is not None else qz(hz[0]) @ qx(hz[1]) @ qy(hz[2])
    return Dh, HEAD[HIP] + Vector(spec["hips_off"])

def foot_min_z(A, Q, sd):
    return min((A + Q @ o).z for o in FOOT_OFF[sd])

def resolve_legs(spec, wfeet, lp=None):
    """wfeet[sd] = (x, y, yaw, pitch, z) world foot; lp[sd] = dict(rel=(x,y,z) pelvis frame, rpitch, relw, toe) or None. Feet never below FLOOR."""
    Dh, Ph = hips_frame(spec)
    legs = {}
    for sd, sg in SIDES:
        x, y, yw, pt, z = wfeet[sd]
        Aw = foot_ankle(x, y, yw, pt, z); Qw = qz(yw) @ qx(pt)
        p0 = Vector((sg * 0.12, -1.0, 0.0))
        w = 0.0; toe = 0.0
        if lp is not None:
            L = lp[sd]; w = max(0.0, min(1.0, L["relw"])); toe = L.get("toe", 0.0)
            Ar = Ph + Dh @ Vector(L["rel"]); Qr = Dh @ qx(L["rpitch"])
            A = Aw.lerp(Ar, w); Q = slerp(Qw, Qr, w)
            pole = p0.lerp(Dh @ p0, w)
        else:
            A, Q, pole = Aw, Qw, p0
        mz = foot_min_z(A, Q, sd)
        if mz < FLOOR + FOOT_MARGIN: A = A + Vector((0, 0, FLOOR + FOOT_MARGIN - mz))
        legs[sd] = {"ankle": A, "foot_q": Q, "pitch": 0.0, "yaw": 0.0, "toe_flat": False, "toe_rel": toe, "pole": tuple(pole), "knee_out": 0.12, "stance": w < 0.5}
    return legs

# ---------------- step timelines (world feet) ----------------
def step_foot(sd, steps, f, peel=R(16)):
    """steps: list of dict(lift, land, to=(x,y,yaw), h, peel_from, settle) for one foot. Heel peels about the ball before lift, lands ball first and lowers the heel."""
    x, y, yw = FOOT0[sd]
    for s in steps:
        x1, y1, yw1 = s["to"]
        pf = s.get("peel_from", s["lift"] - 2); st = s.get("settle", 3); lp = s.get("land_pitch", R(9))
        if f < pf: return (x, y, yw, 0.0, 0.0)
        if f < s["lift"]:
            return (x, y, yw, peel * smooth((f - pf) / max(1e-6, s["lift"] - pf)), 0.0)
        if f < s["land"]:
            u = (f - s["lift"]) / (s["land"] - s["lift"]); e = smooth(u)
            pt = lerp(peel, lp, e) + R(6) * math.sin(math.pi * u)
            return (lerp(x, x1, e), lerp(y, y1, e), lerp(yw, yw1, e), pt, s["h"] * math.sin(math.pi * u) ** 1.2)
        if f < s["land"] + st:
            return (x1, y1, yw1, lp * (1 - smooth((f - s["land"]) / st)), 0.0)
        x, y, yw = x1, y1, yw1
    return (x, y, yw, 0.0, 0.0)

# ---------------- HitHeavy: knockback from the front, 1.20 m back, four steps ----------------
HEAVY_N, HEAVY_D = 38, 1.20
HEAVY_HY = [(0, 0.0), (2, 0.03), (4, 0.10), (8, 0.32), (14, 0.66), (20, 0.95), (26, 1.13), (31, 1.20), (38, 1.20)]
HEAVY_DROP = [(0, 0.0), (3, 0.02), (8, 0.06), (14, 0.07), (20, 0.065), (26, 0.05), (31, 0.03), (36, 0.005), (38, 0.0)]
def _heavy_steps():
    xL, yL, ywL = FOOT0["Left"]; xR, yR, ywR = FOOT0["Right"]
    return {"Right": [dict(lift=3, land=8, to=(xR - 0.01, yR + 0.47, ywR - R(3)), h=0.07, peel_from=1),
                      dict(lift=14, land=20, to=(xR, yR + HEAVY_D, ywR), h=0.07)],
            "Left": [dict(lift=8, land=14, to=(xL + 0.01, yL + 0.90, ywL + R(2)), h=0.08),
                     dict(lift=21, land=27, to=(xL, yL + HEAVY_D, ywL), h=0.04)]}
HEAVY_STEPS = _heavy_steps()
HEAVY_KEYS = [  # upper body: impact snap back, arms fling up/forward, then lean into the stumble to recover, settle into Idle
    (0, dict()),
    (2, dict(hips_rot=(0, -5, 0), spine=(2, -12, 0), chest=(1, -6, 0), head=(-2, -24, 0), L=dict(swing=9, abd=6, elbow=12, shrug=4), Rt=dict(swing=7, abd=5, elbow=10, shrug=3))),
    (4, dict(hips_rot=(2, -8, 0), spine=(4, -18, 2), chest=(2, -9, 1), head=(-3, -34, 3), L=dict(swing=26, abd=20, elbow=30, shrug=7, wrist=10), Rt=dict(swing=20, abd=15, elbow=25, shrug=6))),
    (8, dict(hips_rot=(1, -5, 0), spine=(3, -10, 2), chest=(2, -6, 1), head=(-2, -14, 2), L=dict(swing=40, abd=34, elbow=40, shrug=8, wrist=8), Rt=dict(swing=30, abd=28, elbow=34, shrug=7))),
    (14, dict(hips_rot=(-2, 2, 0), spine=(-3, 4, -2), chest=(-2, 3, 0), head=(1, -2, -1), L=dict(swing=26, abd=30, elbow=34, shrug=5, wrist=4), Rt=dict(swing=20, abd=24, elbow=30, shrug=4))),
    (20, dict(hips_rot=(1, 6, 0), spine=(2, 9, 1), chest=(1, 4, 0), head=(0, 4, 0), L=dict(swing=6, abd=16, elbow=22, shrug=2), Rt=dict(swing=4, abd=14, elbow=18, shrug=2))),
    (26, dict(hips_rot=(0, 4, 0), spine=(0, 6, 0), chest=(0, 2, 0), head=(0, 3, 0), L=dict(swing=-2, abd=6, elbow=10), Rt=dict(swing=-2, abd=5, elbow=8))),
    (32, dict(hips_rot=(0, 1, 0), spine=(0, 2, 0), head=(0, 1, 0), L=dict(abd=2, elbow=3), Rt=dict(abd=1, elbow=2))),
    (38, dict()),
]
def heavy_spec(f):
    ks = [(fk, P_(IDLE0, **d)) for fk, d in HEAVY_KEYS]
    s = interp(ks, f)
    hy = mono0(HEAVY_HY, f); dz = mono0(HEAVY_DROP, f) + HEAVY["extra"].get(f, 0.0)
    ho = Vector(IDLE0["hips_off"]); s["hips_off"] = (ho.x, ho.y + hy, ho.z - dz)
    wf = {sd: step_foot(sd, HEAVY_STEPS[sd], f) for sd in ("Left", "Right")}
    s["legs"] = resolve_legs(s, wf)
    return s
HEAVY = {"extra": {}}
def heavy_prepare():
    """Lower the hips where a planted leg cannot reach its foot (leg length 0.887 m, idle legs are almost straight); smooth and dilate the extra drop."""
    need = {}
    for f in range(HEAVY_N + 1):
        ex = 0.0
        for it in range(10):
            HEAVY["extra"][f] = ex; s = heavy_spec(f); solve(s)
            ov = max(s["_over"][sd + "Leg"] for sd in ("Left", "Right"))
            if ov < 0.0008: break
            ex += ov * 1.15 + 0.001
        need[f] = ex
    n = HEAVY_N; v = [need[f] for f in range(n + 1)]
    for _ in range(2): v = [max(v[max(0, i - 1):i + 2]) for i in range(n + 1)]
    for _ in range(4): v = [max(v[i], 0.25 * v[max(0, i - 1)] + 0.5 * v[i] + 0.25 * v[min(n, i + 1)]) for i in range(n + 1)]
    for _ in range(3): v = [0.25 * v[max(0, i - 1)] + 0.5 * v[i] + 0.25 * v[min(n, i + 1)] if 0 < i < n else v[i] for i in range(n + 1)]
    v = [max(a, b) for a, b in zip(v, [need[f] for f in range(n + 1)])]
    HEAVY["extra"] = {f: v[f] for f in range(n + 1)}
    return {f: round(v[f], 4) for f in range(n + 1) if v[f] > 0}

# ---------------- deaths ----------------
# Each death = scalar keys (interpolated flat-ended monotone) for the body, world-foot step plan, pelvis-relative leg targets blended in with relw,
# then a per-frame floor solve that lifts the hips so no vertex is below FLOOR (and, from 'ground' on, pulls the body down onto it).
def LEGP(relL, relR, rpL=0.0, rpR=0.0, w=0.0, toeL=0.0, toeR=0.0):
    return {"Left": dict(rel=tuple(relL), rpitch=R(rpL), relw=w, toe=R(toeL)), "Right": dict(rel=tuple(relR), rpitch=R(rpR), relw=w, toe=R(toeR))}
IR = None
def armk(abd, swing, elbow, shrug=0.0, sfwd=0.0, wrist=0.0, twist=0.0, curl=0.45, pron=0.0, wrist_roll=0.0):
    return armp(R(abd), R(swing), R(elbow), shrug=R(shrug), sfwd=R(sfwd), wrist=R(wrist), twist=R(twist), curl=curl, pron=R(pron), wrist_roll=R(wrist_roll))
def DK(hips_off, hips_rot, spine, chest, head, head_rel, armL, armR, legp, broll=0.0):
    """broll: body roll (deg) about the WORLD forward axis, applied over hips_rot (rolls a lying body onto one shoulder; + = toward her left when upright)."""
    return {"broll": R(broll), "hips_off": tuple(hips_off), "hips_rot": tuple(R(a) for a in hips_rot), "spine": tuple(R(a) for a in spine), "chest": tuple(R(a) for a in chest),
            "head": tuple(R(a) for a in head), "head_rel": head_rel, "arms": {"Left": armL, "Right": armR}, "lp": legp}

def idle_dk():
    s = copyspec(IDLE0)
    d = DK((0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), 0.0, s["arms"]["Left"], s["arms"]["Right"], LEGP(IDLE_REL["Left"], IDLE_REL["Right"]))
    for k in ("hips_off", "hips_rot", "spine", "chest", "head"): d[k] = tuple(s[k])
    d["head_rel"] = 0.0
    return d

def death_defs():
    I = idle_dk(); iL, iR = I["arms"]["Left"], I["arms"]["Right"]
    rL, rR = IDLE_REL["Left"], IDLE_REL["Right"]
    xL, yL, ywL = FOOT0["Left"]; xR, yR, ywR = FOOT0["Right"]
    hz0 = I["hips_off"][2]
    D = {}
    # ---- DeathForward: struck, stagger one step, knees buckle to a toes-tucked kneel, topple forward onto the front, face turned to her left ----
    kneelL = (rL[0] + 0.01, rL[1] + 0.40, rL[2] + 0.36)    # pelvis frame: shins back under the thighs
    kneelR = (rR[0] - 0.01, rR[1] + 0.40, rR[2] + 0.36)
    proneL = (rL[0] + 0.03, rL[1] - 0.04, rL[2] + 0.02)    # pelvis frame (prone: pelvis +Y = world up): legs extended along the floor
    proneR = (rR[0] - 0.05, rR[1] - 0.02, rR[2] + 0.04)
    D["DeathForward"] = dict(N=60, hold=50, ground=31, impact=2, steps={
        "Right": [dict(lift=4, land=10, to=(xR - 0.01, yR - 0.26, ywR + R(3)), h=0.06, peel_from=3)], "Left": []},
        pitch_plan={"Left": [(0, 0.0), (12, 0.0), (17, 30.0), (22, 62.0)], "Right": [(0, 0.0), (13, 0.0), (18, 30.0), (23, 60.0)]},
        keys=[
            (0, I),
            (3, DK((0, -0.02, hz0 - 0.02), (0, 9, 0), (0, 10, 0), (0, 5, 0), (0, 12, 0), 0.0,
                   armk(16, -8, 22, shrug=4, wrist=8, twist=10), armk(22, -6, 26, shrug=4, wrist=10, twist=10), LEGP(rL, rR))),
            (10, DK((0, -0.10, hz0 - 0.12), (2, 16, -2), (2, 14, -2), (1, 6, 0), (0, 26, 0), 0.2,
                    armk(14, 6, 20, wrist=6, twist=8, curl=0.3), armk(18, 8, 24, wrist=6, twist=8, curl=0.35), LEGP(rL, rR))),
            (16, DK((0, -0.13, hz0 - 0.34), (3, 10, -3), (2, 14, -3), (1, 8, 0), (0, 30, 0), 0.5,
                    armk(12, 12, 18, wrist=4, twist=6, curl=0.3), armk(16, 14, 20, wrist=4, twist=6, curl=0.35), LEGP(kneelL, kneelR, 0, 0, 0.0))),
            (22, DK((0, -0.16, hz0 - 0.50), (3, 18, -4), (2, 16, -4), (1, 8, -2), (-6, 16, 0), 0.8,
                    armk(18, 30, 16, wrist=-6, twist=6, curl=0.25), armk(20, 26, 18, wrist=-4, twist=6, curl=0.35), LEGP(kneelL, kneelR, 0, 0, 0.0))),
            (27, DK((0, -0.30, hz0 - 0.62), (4, 48, -6), (3, 12, -4), (2, 6, -2), (-10, -14, 0), 1.0,
                    armk(30, 72, 24, wrist=-22, twist=4, curl=0.2), armk(24, 36, 44, wrist=-10, twist=4, curl=0.3, pron=-15, wrist_roll=15), LEGP(kneelL, kneelR, 0, 0, 0.35))),
            (31, DK((0, -0.44, hz0 - 0.78), (5, 80, -8), (3, 6, -6), (2, 2, -3), (-18, -18, 4), 1.0,
                    armk(48, 70, 40, wrist=-25, twist=4, curl=0.25), armk(22, 22, 36, wrist=-8, twist=4, curl=0.3, pron=-35, wrist_roll=35), LEGP(proneL, proneR, 30, 30, 0.85))),
            (35, DK((0, -0.48, hz0 - 0.80), (5, 88, -9), (3, -3, -7), (2, -3, -4), (-34, -10, 10), 1.0,
                    armk(70, 14, 22, wrist=-14, twist=0, curl=0.35), armk(17, 4, 22, wrist=-6, twist=4, curl=0.35, pron=-50, wrist_roll=50), LEGP(proneL, proneR, 40, 38, 1.0))),
            (40, DK((0, -0.48, hz0 - 0.80), (5, 87, -9), (3, 1, -7), (2, 1, -5), (-42, -6, 12), 1.0,
                    armk(82, 6, 14, wrist=-10, twist=-4, curl=0.45), armk(15, 7, 11, wrist=-4, twist=4, curl=0.4, pron=-45, wrist_roll=45), LEGP(proneL, proneR, 44, 40, 1.0))),
            (50, DK((0, -0.48, hz0 - 0.80), (5, 88, -9), (3, 0, -7), (2, 0, -5), (-44, -6, 12), 1.0,
                    armk(84, 6, 14, wrist=-10, twist=-4, curl=0.5), armk(14, 6, 10, wrist=-4, twist=4, curl=0.45), LEGP(proneL, proneR, 46, 42, 1.0))),
            (60, None)])
    # ---- DeathBackward: struck from the front, staggers one step back, sits down hard behind the feet, rolls onto the back, head to her right ----
    sitL = (rL[0] + 0.02, rL[1] - 0.42, rL[2] + 0.42)       # pelvis frame: knees up, feet in front
    sitR = (rR[0] - 0.03, rR[1] - 0.36, rR[2] + 0.38)
    supL = (rL[0] + 0.06, rL[1] + 0.05, rL[2] + 0.06)       # pelvis frame (supine: pelvis +Y = world down): left knee a little bent, right leg straight
    supR = (rR[0] - 0.06, rR[1] + 0.05, rR[2] + 0.01)
    D["DeathBackward"] = dict(N=56, hold=46, ground=19, impact=2, steps={
        "Right": [dict(lift=3, land=9, to=(xR - 0.02, yR + 0.30, ywR - R(6)), h=0.06, peel_from=2)], "Left": []},
        pitch_plan={"Left": [(0, 0.0), (11, 0.0), (17, -18.0)], "Right": [(0, 0.0), (12, 0.0), (18, -16.0)]},
        keys=[
            (0, I),
            (3, DK((0, 0.03, hz0 - 0.02), (0, -7, 0), (2, -12, 0), (1, -6, 0), (-2, -26, 2), 0.0,
                   armk(20, 16, 32, shrug=5, wrist=10, twist=12), armk(26, 12, 30, shrug=5, wrist=10, twist=12), LEGP(rL, rR))),
            (9, DK((0, 0.14, hz0 - 0.14), (0, -6, 0), (1, -6, 0), (0, -3, 0), (-1, -10, 0), 0.0,
                   armk(26, 10, 34, shrug=3, wrist=6, twist=10), armk(30, 6, 30, shrug=3, wrist=6, twist=10), LEGP(rL, rR))),
            (14, DK((0, 0.30, hz0 - 0.38), (0, 14, 0), (0, 16, 0), (0, 6, 0), (0, 10, 0), 0.4,
                    armk(30, -18, 26, wrist=4, twist=8, curl=0.3), armk(32, -20, 26, wrist=4, twist=8, curl=0.35), LEGP(sitL, sitR, 0, 0, 0.0))),
            (19, DK((0, 0.46, hz0 - 0.70), (0, -6, 0), (0, 10, 0), (0, 4, 0), (0, 20, 0), 1.0,
                    armk(34, -36, 20, wrist=-10, twist=8, curl=0.25), armk(34, -38, 20, wrist=-10, twist=8, curl=0.3), LEGP(sitL, sitR, -10, -10, 0.5))),
            (24, DK((0, 0.58, hz0 - 0.78), (0, -42, 0), (0, 2, 0), (0, 0, 0), (0, 24, 0), 1.0,
                    armk(44, -20, 26, wrist=-6, twist=6, curl=0.3), armk(44, -22, 26, wrist=-6, twist=6, curl=0.35), LEGP(sitL, sitR, -6, -6, 1.0))),
            (29, DK((0, 0.66, hz0 - 0.82), (0, -84, 0), (0, -4, 0), (0, -2, 0), (0, 18, 0), 1.0,
                    armk(60, -6, 30, wrist=-4, twist=4, curl=0.35), armk(58, -6, 30, wrist=-4, twist=4, curl=0.4), LEGP(supL, (rR[0] - 0.05, rR[1] - 0.06, rR[2] + 0.08), 10, 12, 1.0))),
            (33, DK((0, 0.68, hz0 - 0.83), (0, -90, 0), (0, 3, 0), (0, 2, 0), (-14, 16, -4), 1.0,
                    armk(64, -8, 16, wrist=-2, twist=0, curl=0.45), armk(60, -8, 16, wrist=-2, twist=2, curl=0.45), LEGP(supL, supR, 16, 18, 1.0))),
            (38, DK((0, 0.68, hz0 - 0.83), (0, -89, 0), (0, -1, 0), (0, 0, 0), (-22, 24, -6), 1.0,
                    armk(70, -12, 12, wrist=0, twist=-4, curl=0.5), armk(64, -12, 12, wrist=0, twist=-2, curl=0.5), LEGP(supL, supR, 20, 22, 1.0))),
            (46, DK((0, 0.68, hz0 - 0.83), (0, -90, 0), (0, 0, 0), (0, 0, 0), (-24, 26, -6), 1.0,
                    armk(70, -12, 12, wrist=0, twist=-4, curl=0.55), armk(64, -12, 12, wrist=0, twist=-2, curl=0.55), LEGP(supL, supR, 22, 24, 1.0))),
            (56, None)])
    for nm, d in D.items():   # hold: the last key repeats the hold key exactly; the hold key carries the floor-fitted offsets (FIT, see fit_rest)
        d["keys"][-1] = (d["keys"][-1][0], d["keys"][-2][1])
        d["base_hold"] = copy.deepcopy(d["keys"][-2][1])
        apply_fit(nm, D, FIT.get(nm, {}))
    return D

# ---------------- rest fit: coordinate descent on the hold pose so the body lies ON the floor (region gaps) and the knife stays above it ----------------
import copy
FIT_PAR = ["broll", "hlean", "slean", "clean", "hpitch", "hyaw", "hroll", "legy", "swL", "swR", "abdL", "abdR", "pronR", "rollR"]
FIT_LIM = {"broll": 40, "hlean": 12, "slean": 16, "clean": 10, "hpitch": 32, "hyaw": 25, "hroll": 25, "legy": 0.14, "swL": 20, "swR": 20, "abdL": 20, "abdR": 20, "pronR": 90, "rollR": 60}
FIT_W = {"torso": 2.0, "pelvis": 2.0, "L_thigh": 1.0, "R_thigh": 1.0, "L_calf": 0.5, "R_calf": 0.5, "L_arm": 0.6, "R_arm": 0.6, "head_hat": 0.6}
# fitted 2026-12-06 with `-- --fit DeathForward DeathBackward` (degrees, legy in m); applied to the hold key
FIT = {"DeathForward": {"broll": 1.0, "slean": 8.0, "clean": -10.0, "hroll": 16.0, "legy": 0.08, "swL": 8.0, "pronR": -45.0, "rollR": 45.0},
       "DeathBackward": {"broll": -9.0, "hlean": 8.0, "clean": -8.0, "hyaw": -5.0, "swL": -20.0, "swR": -1.0, "abdR": 10.0, "pronR": -69.0, "rollR": 18.0}}
def apply_fit(nm, D, x):
    d = D[nm]; base = d["base_hold"]; H = d["keys"][-2][1]
    g = lambda k: x.get(k, 0.0)
    H.clear(); H.update(copy.deepcopy(base))
    H["broll"] = base["broll"] + R(g("broll"))
    H["hips_rot"] = (base["hips_rot"][0], base["hips_rot"][1] + R(g("hlean")), base["hips_rot"][2])
    H["spine"] = (base["spine"][0], base["spine"][1] + R(g("slean")), base["spine"][2])
    H["chest"] = (base["chest"][0], base["chest"][1] + R(g("clean")), base["chest"][2])
    H["head"] = (base["head"][0] + R(g("hyaw")), base["head"][1] + R(g("hpitch")), base["head"][2] + R(g("hroll")))
    for sd in ("Left", "Right"):
        r = base["lp"][sd]["rel"]; H["lp"][sd]["rel"] = (r[0], r[1] + g("legy"), r[2])
    aL, aR = H["arms"]["Left"], H["arms"]["Right"]
    aL["swing"] += R(g("swL")); aR["swing"] += R(g("swR")); aL["abd"] += R(g("abdL")); aR["abd"] += R(g("abdR"))
    aR["pron"] = aR.get("pron", 0.0) + R(g("pronR")); aR["wrist_roll"] = aR.get("wrist_roll", 0.0) + R(g("rollR"))

def rest_eval(nm):
    d = DEATHS[nm]; f = d["hold"]; DEATH_CORR.setdefault(nm, {}); cz = 0.0
    for it in range(6):
        DEATH_CORR[nm][f] = cz; s = death_raw(nm, f); apply_pose(solve(s)[0]); mz, P = body_min_z()
        if abs(FLOOR - mz) < 3e-4: break
        cz += FLOOR - mz
    gaps = {k: (float(P[m, 2].min()) - FLOOR) * 1000 for k, m in REGIONS.items()}
    _, kp = knife_world_pts(); kz = (min(p.z for p in kp) - FLOOR) * 1000; ktop = (max(p.z for p in kp) - FLOOR) * 1000
    return gaps, kz, ktop

def fit_rest(nm, x0=None, only=None):
    x = {k: 0.0 for k in FIT_PAR}; x.update(x0 or {})
    KW = [0.0]
    def cost(x):
        apply_fit(nm, DEATHS, x); g, kz, ktop = rest_eval(nm)
        c = sum(FIT_W[k] * max(0.0, g[k]) for k in FIT_W) + sum(0.4 * abs(v) for k, v in x.items() if k not in ("legy", "pronR", "rollR")) + 100 * abs(x["legy"])
        c += 0.05 * (abs(x["pronR"]) + abs(x["rollR"])) + KW[0] * (5.0 * max(0.0, 5.0 - kz) + 0.5 * max(0.0, ktop - 80.0))   # knife: above the floor, lying rather than standing up
        return c, (g, kz, ktop)
    c, info = cost(x); start = (round(c, 1), info)
    # stage 1: body only (knife ignored); stage 2: everything, knife clearance on
    stages = ((0, (8.0, 4.0, 2.0, 1.0), [k for k in FIT_PAR if k not in ("pronR", "rollR")]), (1, (8.0, 4.0, 2.0, 1.0), FIT_PAR)) if only is None else ((1, (8.0, 4.0, 2.0, 1.0), only),)
    for stage, steps, pars in stages:
      KW[0] = float(stage); c, info = cost(x)
      for step in steps:
        improved, rounds = True, 0
        while improved and rounds < 4:
            improved = False; rounds += 1
            for k in pars:
                st = step * (0.01 if k == "legy" else (3.0 if k in ("pronR", "rollR") else 1.0))
                for sg in (1, -1):
                    y = dict(x); y[k] = max(-FIT_LIM[k], min(FIT_LIM[k], x[k] + sg * st))
                    if y[k] == x[k]: continue
                    c2, i2 = cost(y)
                    if c2 < c - 0.05: x, c, info = y, c2, i2; improved = True; break
    apply_fit(nm, DEATHS, x)
    return {"x": {k: round(v, 3) for k, v in x.items() if v}, "cost": round(c, 1), "start_cost": start[0],
            "gaps": {k: round(v, 1) for k, v in info[0].items()}, "knife_min_mm": round(info[1], 1), "knife_top_mm": round(info[2], 1)}
DEATHS = None
DEATH_CORR = {}

def death_raw(name, f):
    d = DEATHS[name]
    ks = [(fk, {k: v for k, v in s.items() if k != "lp"}) for fk, s in d["keys"]]
    lks = [(fk, s["lp"]) for fk, s in d["keys"]]
    s = interp(ks, f); lp = interp(lks, f)
    hr = s["hips_rot"]; s["hips_q"] = qy(s.get("broll", 0.0)) @ qz(hr[0]) @ qx(hr[1]) @ qy(hr[2])
    wf = {}
    for sd in ("Left", "Right"):
        x, y, yw, pt, z = step_foot(sd, d["steps"][sd], f)
        pp = R(mono0(d["pitch_plan"][sd], f))
        if abs(pp) > abs(pt): pt = pp
        wf[sd] = (x, y, yw, pt, z)
    cz = DEATH_CORR.get(name, {}).get(f, 0.0)
    ho = s["hips_off"]; s["hips_off"] = (ho[0], ho[1], ho[2] + cz)
    s["legs"] = resolve_legs(s, wf, lp)
    return s

def body_min_z(mask=None):
    P = eval_mesh_world(); return float(P[:, 2].min() if mask is None else P[mask, 2].min()), P

def death_prepare(name):
    """Per-frame hips lift: no vertex below FLOOR; from d['ground'] on the lowest vertex sits on FLOOR (the body rests on it). Then a smoothing that never lowers below need."""
    d = DEATHS[name]; n = d["N"]; DEATH_CORR[name] = {}
    need = {}
    for f in range(n + 1):
        if f > d["hold"]: need[f] = need[d["hold"]]; continue
        cz = 0.0
        for it in range(14):
            DEATH_CORR[name][f] = cz
            s = death_raw(name, f); apply_pose(solve(s)[0])
            mz, _ = body_min_z()
            dz = (FLOOR - mz) if f >= d["ground"] else max(0.0, FLOOR - mz)
            if abs(dz) < 0.0002: break
            cz += dz * (1.0 if it < 6 else 0.6)
        need[f] = cz
    v = [need[f] for f in range(n + 1)]
    g = d["ground"]
    # before ground contact: smooth upward-only; at and after contact: the exact contact value (rest on the floor)
    for _ in range(3):
        v = [max(v[i], 0.25 * v[max(0, i - 1)] + 0.5 * v[i] + 0.25 * v[min(n, i + 1)]) if 0 < i < g else v[i] for i in range(n + 1)]
    DEATH_CORR[name] = {f: v[f] for f in range(n + 1)}
    return {f: round(v[f], 4) for f in range(n + 1)}

# ---------------- build ----------------
def write_action(name, N, spec_fn):
    aname = "CanopyScout_" + name
    act = bpy.data.actions.get(aname)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(aname); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    prev = {}; over = 0.0
    for f in range(N + 1):
        spec = spec_fn(f)
        pose, _, _ = solve(spec)
        over = max([over] + [spec["_over"][sd + "Leg"] for sd in ("Left", "Right") if spec["legs"][sd].get("stance", True)])
        pose["CC_Base_UpperJaw"] = (Quaternion((0, 0, 1), R(JAW_OPEN)), None)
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
    return act, over

def build(name):
    if name in HITS:
        ks = hit_spec_keys(name); N = HITS[name]["N"]
        def fn(f):
            s = interp(ks, f); s["legs"] = copyspec(IDLE0)["legs"]; return s
        act, over = write_action(name, N, fn)
        act["jam049"] = json.dumps({"kind": "hit", "impact_f": HITS[name]["impact"], "peak_f": HITS[name]["peak"]})
        return act, {"frames": N, "overreach_m": round(over, 4)}
    if name == "HitHeavy":
        extra = heavy_prepare()
        act, over = write_action(name, HEAVY_N, heavy_spec)
        act["jam049"] = json.dumps({"kind": "heavy", "impact_f": 2, "steps": {k: [(s["lift"], s["land"]) for s in v] for k, v in HEAVY_STEPS.items()}})
        return act, {"frames": HEAVY_N, "overreach_m": round(over, 4), "extra_drop": extra}
    corr = death_prepare(name); d = DEATHS[name]
    act, over = write_action(name, d["N"], lambda f: death_raw(name, f))
    act["jam049"] = json.dumps({"kind": "death", "impact_f": d["impact"], "ground_f": d["ground"], "hold_f": d["hold"]})
    return act, {"frames": d["N"], "overreach_m": round(over, 4), "floor_corr": corr}

# ---------------- metrics ----------------
def _mask(keys): return np.array([any(k in d for k in keys) for d in DOM])
REGIONS = {"head_hat": HEADR, "torso": TORSOR & ~_mask(("Hip", "Pelvis")), "pelvis": _mask(("Hip", "Pelvis")) & ~ARMS_,
           "L_thigh": _mask(("L_Thigh",)), "R_thigh": _mask(("R_Thigh",)), "L_calf": _mask(("L_Calf", "L_Knee")), "R_calf": _mask(("R_Calf", "R_Knee")),
           "L_foot": FOOTV["Left"], "R_foot": FOOTV["Right"], "L_arm": LARMV, "R_arm": RARMV}
def metrics(name, act):
    sc = bpy.context.scene; arm.animation_data.action = act; N = int(act["jam019_frames"]); info = json.loads(act["jam049"])
    Ps, rots, coms, kz = [], [], [], []
    for f in range(N + 1):
        sc.frame_set(f); vl.update(); Ps.append(eval_mesh_world())
        rots.append({pb.name: (arm.matrix_world.to_quaternion() @ pb.matrix.to_quaternion()) for pb in arm.pose.bones})
        coms.append(com_from_pose().copy())
        M, kp = knife_world_pts(); kz.append(min(p.z for p in kp))
    ia = bpy.data.actions["CanopyScout_Idle"]; arm.animation_data.action = ia; sc.frame_set(0); vl.update(); PI = eval_mesh_world(); arm.animation_data.action = act
    out = {"frames": N, "len_s": round(N / FPS, 4), "impact_f": info.get("impact_f")}
    out["start_vs_idle0_mm"] = round(float(np.abs(Ps[0] - PI).max()) * 1000, 3)
    if info["kind"] == "hit": out["end_vs_idle0_mm"] = round(float(np.abs(Ps[N] - PI).max()) * 1000, 3)
    if info["kind"] == "heavy": out["end_vs_idle0_shifted_mm"] = round(float(np.abs(Ps[N] - (PI + np.array([0, HEAVY_D, 0]))).max()) * 1000, 3)
    out["com_start"] = [round(v, 4) for v in coms[0]]; out["com_end"] = [round(v, 4) for v in coms[-1]]
    out["com_net_xy_m"] = round(math.hypot(coms[-1].x - coms[0].x, coms[-1].y - coms[0].y), 4)
    out["com_max_dev_xy_m"] = round(max(math.hypot(c.x - coms[0].x, c.y - coms[0].y) for c in coms), 4)
    out["com_z_start_end"] = [round(coms[0].z, 3), round(coms[-1].z, 3)]
    # floor
    mins = [float(P[:, 2].min()) for P in Ps]
    out["mesh_min_z_mm"] = round(min(mins) * 1000, 2); out["mesh_min_z_f"] = int(np.argmin(mins))
    out["knife_min_z_mm"] = round(min(kz) * 1000, 1)
    # foot slide while down
    slide = {}
    for sd in ("Left", "Right"):
        m = FOOTV[sd]; mx = 0.0; wf = None
        for f in range(N):
            a, b = Ps[f][m], Ps[f + 1][m]
            cnt = (a[:, 2] < FLOOR + 0.012) & (b[:, 2] < FLOOR + 0.012)
            if cnt.sum() < 5: continue
            dd = np.linalg.norm((b[cnt] - a[cnt])[:, :2], axis=1); v = float(np.median(dd))
            if v > mx: mx, wf = v, f
        slide[sd] = [round(mx * 1000, 2), wf]
    out["foot_slide_median_mm_per_f_while_down"] = slide
    # per-frame world bone rotation step
    steps = {}
    for f in range(N):
        for bn, q in rots[f].items():
            ang = math.degrees(2 * math.acos(min(1.0, abs(q.dot(rots[f + 1][bn])))))
            if ang > steps.get(bn, (0, 0))[0]: steps[bn] = (round(ang, 2), f + 1)
    core = [b for b in steps if not any(k in b for k in ("Index", "Mid", "Ring", "Pinky", "Thumb", "Twist", "Toe", "Jaw", "Eye", "Tongue", "Teeth", "Breast", "Facial"))]
    out["worst_bone_step_deg"] = sorted(((b, steps[b]) for b in core), key=lambda kv: -kv[1][0])[:6]
    acc = [float(np.abs(Ps[f + 1] - 2 * Ps[f] + Ps[f - 1]).max()) for f in range(1, N)]
    out["max_vertex_accel_mm"] = round(max(acc) * 1000, 1); out["max_vertex_accel_f"] = int(np.argmax(acc)) + 1
    out["max_vertex_step_mm"] = round(max(float(np.linalg.norm(Ps[f + 1] - Ps[f], axis=1).max()) for f in range(N)) * 1000, 1)
    if info["kind"] == "hit":
        Nn = None; dep = 0.0
        for f in range(N + 1):
            sc.frame_set(f); vl.update(); P = Ps[f]; Nn = eval_normals()
            M, kp = knife_world_pts(); kt, _ = pen(kp, P, Nn, TORSOR); dep = max(dep, kt)
        out["knife_torso_pen_cm"] = round(dep * 100, 2)
    if info["kind"] == "death":
        P = Ps[N]; h = info["hold_f"]
        out["hold_frames"] = [h, N]; out["hold_max_vertex_move_mm"] = round(max(float(np.abs(Ps[f] - Ps[h]).max()) for f in range(h, N + 1)) * 1000, 3)
        out["final_region_gap_mm"] = {k: round((float(P[m, 2].min()) - FLOOR) * 1000, 1) for k, m in REGIONS.items() if m.any()}
        out["final_verts_within_15mm_of_floor"] = int((P[:, 2] < FLOOR + 0.015).sum())
        out["ground_f"] = info["ground_f"]
        out["below_floor_mm_by_frame"] = [round(min(0.0, m - FLOOR) * 1000, 2) for m in mins]
        out["knife_min_z_mm_by_frame"] = [round((k - FLOOR) * 1000, 1) for k in kz]
    return out

# ---------------- review: rows = front, side, three-quarter (fixed orthographic cameras), columns = key frames ----------------
def review(names, out_dir, res=260):
    sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
    import bx_review
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"; sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
    sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
    sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
    mesh.color = (0.85, 0.80, 0.72, 1)
    def box(nm, loc, dim, col):
        bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = nm; o.dimensions = dim; o.color = col; return o
    _rg = bpy.data.objects.get("CSA_RopeGuide")
    if _rg: _rg.hide_render = True
    box("FLOOR", (0, 0, FLOOR - 0.01), (8.0, 8.0, 0.02), (0.30, 0.33, 0.36, 1))
    for i in range(-15, 16):
        major = i % 5 == 0
        box("GX%d" % i, (0, i * 0.1, FLOOR + 0.0005), (3.0, 0.006 if major else 0.003, 0.001), (0.9, 0.2, 0.15, 1) if i == 0 else ((0.6, 0.62, 0.66, 1) if major else (0.42, 0.45, 0.5, 1)))
        box("GY%d" % i, (i * 0.1, 0, FLOOR + 0.0005), (0.006 if major else 0.003, 3.0, 0.001), (0.2, 0.5, 0.95, 1) if i == 0 else ((0.6, 0.62, 0.66, 1) if major else (0.42, 0.45, 0.5, 1)))
    kob = knife_object()
    cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"
    DIRS = {"front": Vector((0, -1, 0.04)), "side": Vector((-1, 0, 0.04)), "threeq": Vector((-0.8, -1, 0.45))}
    out = {}
    for nm in names:
        act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act; N = int(act["jam019_frames"]); info = json.loads(act["jam049"])
        if info["kind"] == "hit": frames = [0, 2, 4, 6, 8, 11, N]; ctr = Vector((0, 0, 0.85)); span = 2.0
        elif info["kind"] == "heavy": frames = [0, 2, 4, 8, 11, 14, 17, 20, 24, 27, 31, N]; ctr = Vector((0, HEAVY_D / 2, 0.85)); span = 2.9
        else:
            d = DEATHS[nm]; frames = [0, 3, 7, 10, 14, 18, 22, 26, 29, 32, 36, 42, d["hold"], N]
            sc.frame_set(N); vl.update(); ce = com_from_pose(); ctr = Vector((0, ce.y / 2, 0.75)); span = 3.0
        paths, labels = [], []
        for v in ("front", "side", "threeq"):
            for f in frames:
                sc.frame_set(f); vl.update()
                dv = DIRS[v].normalized(); cam.data.ortho_scale = span
                cam.location = ctr + dv * 9.0; cam.rotation_euler = (-dv).to_track_quat("-Z", "Y").to_euler()
                cam.data.clip_start, cam.data.clip_end = 0.1, 30
                sc.render.resolution_x = sc.render.resolution_y = res
                p = os.path.join(out_dir, "_%s_%s_f%02d.png" % (nm, v, f)); sc.render.filepath = p
                bpy.ops.render.render(write_still=True); paths.append(p); labels.append("%s f%d" % (v, f))
        sheet = bx_review._tile(paths, 3, len(frames), os.path.join(out_dir, "CanopyScout_%s_sheet.png" % nm), labels)
        for p in paths: os.remove(p)
        out[nm] = {"sheet": sheet, "frames": frames}
    return out

ALL = ["HitFront", "HitBack", "HitLeft", "HitRight", "HitHeavy", "DeathForward", "DeathBackward"]
if __name__ == "__main__" or True:
    DEATHS = death_defs()
    if "--fit" in ARGS:
        arm.animation_data.action = None
        only = _opt("--only"); only = only.split(",") if only else None
        print("RESULT " + json.dumps({nm: fit_rest(nm, FIT.get(nm), only) for nm in [a for a in ARGS if a in ("DeathForward", "DeathBackward")]}))
        raise SystemExit(0)
    want = [a for a in ARGS if not a.startswith("-") and a in ALL] or ALL
    REP = {}; MET = {}
    for nm in want:
        act, rep = build(nm); REP[nm] = rep
    if "--metrics" in ARGS:
        for nm in want:
            MET[nm] = metrics(nm, bpy.data.actions["CanopyScout_" + nm])
            REP[nm]["metrics"] = {k: v for k, v in MET[nm].items() if k not in ("below_floor_mm_by_frame",)}
        out = _opt("--metrics"); os.makedirs(os.path.dirname(out), exist_ok=True); json.dump(MET, open(out, "w"), indent=1, default=str)
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_batches.py", "csa_knife.py", "csa_hit.py"):
        p = os.path.join(BUILD, t); tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    if "--review" in ARGS:   # after the save: review objects are never written to the .blend
        REP["review"] = review(want, _opt("--review"))
    print("RESULT " + json.dumps(REP, default=str))
