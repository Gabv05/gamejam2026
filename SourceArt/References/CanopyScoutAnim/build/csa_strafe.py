# JAM-050: Canopy Scout 8-way combat STRAFE loops (knife READY upper body, body faces forward, root motion carries the move).
# Walk ring (1.5 m/s) and run ring (4.0 m/s): StrafeWalk/StrafeRun x Fwd, FwdL, Left, BackL, Back, BackR, Right, FwdR (+ StrafeIdle, in place).
# 30 fps loops; the hips TRANSLATE at the authored velocity (the last frame = the first frame moved by one stride), feet are authored in WORLD
# space: a planted foot keeps its exact contact (heel/ball pivot), so slide is 0 by construction. Phase contract (all 16 clips):
# LEFT foot contact at normalized time 0.0, RIGHT foot contact at 0.5.
# Leg plan per direction (Blender armature space: forward -Y, character's left +X, up +Z):
#   lanes = idle lanes rotated with the hip yaw psi, plus a fore/aft stagger for the lateral component, so the feet never share a lane:
#   forward family (Fwd..Left/Right) = cross-over in FRONT: moving left the right (trailing) foot travels in the front lane, the left in the back lane;
#   back diagonals use a small reversed stagger (the lane flip sits between Left/Right and BackL/BackR, the least-used pair).
#   Hips yaw toward the travel (forward family) or away from it (back diagonals); spine+chest counter-twist so the shoulders keep one world facing.
# Upper body = the KnifeSlash READY stance (csa_knife.py): right-arm wrist IK in rest-chest space, solved blade angles, left guard arm, world-stable head.
# Run: Blender -b SourceArt/Blender/CanopyScoutStrafe.blend --factory-startup --python-exit-code 1 -P csa_strafe.py -- [Clip ...] [--nosave] [--metrics OUT.json] [--review DIR]
import bpy, sys, os, math, json
assert bpy.data.filepath.endswith("CanopyScoutStrafe.blend"), "JAM-050 works only in CanopyScoutStrafe.blend: " + bpy.data.filepath
BUILD = "/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build"
__file__ = os.path.join(BUILD, "csa_strafe.py")
src = open(os.path.join(BUILD, "csa_knife.py")).read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def _opt(k, d=None): return ARGS[ARGS.index(k) + 1] if k in ARGS else d

# ---- solver extension (local): per-leg knee pole lg["pole"], spec["spine_q"] / spec["chest_q"] quaternions; absent = shared behaviour ----
_ssrc = open(os.path.join(BUILD, "csa_solver.py")).read()
_fn = _ssrc[_ssrc.index("def solve(spec):"):_ssrc.index("# centre of mass from segment")]
for _old, _new in (
        ('pole = Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0))).normalized()',
         'pole = (Vector(lg["pole"]) if lg.get("pole") is not None else Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0)))).normalized()'),
        ('qs = Quaternion().slerp(qz(sp[0]) @ qx(sp[1]) @ qy(sp[2]), 0.5)',
         'qs = Quaternion().slerp(Quaternion(spec["spine_q"]) if spec.get("spine_q") is not None else qz(sp[0]) @ qx(sp[1]) @ qy(sp[2]), 0.5)'),
        ('fk("CC_Base_Spine02", qz(ch[0]) @ qx(ch[1]) @ qy(ch[2]))',
         'fk("CC_Base_Spine02", Quaternion(spec["chest_q"]) if spec.get("chest_q") is not None else qz(ch[0]) @ qx(ch[1]) @ qy(ch[2]))')):
    assert _old in _fn, _old
    _fn = _fn.replace(_old, _new)
exec(_fn, K.__dict__)
solve = K.solve

REACH_STANCE = 0.99                # stance hip-to-ankle distance cap (fraction of thigh + shin): knee keeps ~16 deg of flex
KPF = int(_opt("--kpf", "2"))   # keys per 30 fps frame: 2 = the FBX is sampled at 60 Hz (30 fps keys let a planted foot drift up to 17 mm between keys at runtime)
PINKY2_OPEN = float(_opt("--pinky", "1.0"))    # deg about the right-hand curl axis (+ lowers the muscle; measured: -1 gave 1.022)
JAW_OPEN = 0.8        # rest Jaw Close reads 1.029 on the avatar: open 0.8 deg so the muscle stays inside -1..1
DIRS = {"Fwd": 0, "FwdL": 45, "Left": 90, "BackL": 135, "Back": 180, "BackR": -135, "Right": -90, "FwdR": -45}   # + = toward the character's left
GAITS = {
    # N frames per loop (even: right contact at N/2), v m/s, d duty, lift m, rolls (rad), bob m (+ = high at mid-stance), sway m,
    # yaw_osc / roll (pelvis), lean_f / lean_lat (pelvis lean into the travel), w lane half width, a_s / b_s stagger (forward / back family),
    # bulge (swing arc away from the other foot), psi = hip yaw (deg) for diagonal, lateral, back diagonal.
    "Walk": dict(N=24, v=1.5, d=0.58, lift=0.075, heel=R(12), toeoff=R(26), ball=R(10), balloff=R(14), bob=0.010, bob_sign=1.0, sway=0.016,
                 yaw_osc=R(4), roll=R(2.5), lean_f=R(2), lean_lat=R(2), w=0.10, a_s=0.13, b_s=0.10, bulge=0.03, psi=(12, 30, 10), chest_lean=R(10), yc=0.02, spread=0.08),
    "Run": dict(N=20, v=4.0, d=0.32, lift=0.13, heel=R(8), toeoff=R(34), ball=R(12), balloff=R(28), bob=0.015, bob_sign=-1.0, sway=0.012,
                yaw_osc=R(6), roll=R(3), lean_f=R(6), lean_lat=R(4), w=0.09, a_s=0.20, b_s=0.12, bulge=0.04, psi=(18, 36, 15), chest_lean=R(12), yc=0.05, spread=0.0),
}
HIP_YAW0 = R(3)       # hips +3 deg, READY chest twist -6 deg relative: shoulders -3 deg, body average ~0 (bladed knife stance, faces +Z)
CHEST_YAW = R(-3)

def rot2(v, a): c, s = math.cos(a), math.sin(a); return Vector((v[0] * c - v[1] * s, v[0] * s + v[1] * c))
# Rolling pivots measured on the boot: the boot front is weighted rigidly to the Foot bone, so the shared BALL (-0.18) lets the toe cap dip ~1 cm
# under the floor at toe-off. Pivot = the Foot-weighted vertex that supports the boot at the largest pitch used (40 deg heel up / 25 deg toe up):
# every other sole vertex stays above the floor for all smaller pitches, and the pivot itself never moves (0 slide).
def _support(sd, th):
    m = DOM == S(sd, "Foot"); V = RCO[m] - np.array(HEAD[S(sd, "Foot")])
    zr = V[:, 1] * math.sin(th) + V[:, 2] * math.cos(th); i = int(np.argmin(zr))
    return Vector((0.0, float(V[i, 1]), float(V[i, 2])))
PIV = {sd: {"ball": _support(sd, R(40)), "heel": _support(sd, R(-25))} for sd in ("Left", "Right")}
def foot_ankle(x, y, yaw, pitch, z=0.0, sd="Left"):
    """World ankle for a foot whose flat-reference ankle is (x, y); pitch > 0 = heel up about the ball, < 0 = toe up about the heel."""
    qy_ = qz(yaw); flat = Vector((x, y, ANK_H + z))
    off = PIV[sd]["ball"] if pitch >= 0 else PIV[sd]["heel"]
    return flat + qy_ @ off - qy_ @ qx(pitch) @ off

class Clip:
    def __init__(self, gait, dname):
        g = GAITS[gait]; self.g = g; self.gait = gait; self.dname = dname
        self.name = "Strafe%s%s" % (gait, dname)
        self.N = g["N"]; self.T = self.N / FPS; self.d = g["d"]
        th = R(DIRS[dname]); self.theta = th
        self.u = Vector((math.sin(th), -math.cos(th)))           # travel (Blender XY)
        self.V = self.u * g["v"]; self.S = self.V * self.T         # stride (per loop)
        a = abs(DIRS[dname]); sg = 1.0 if DIRS[dname] >= 0 else -1.0
        A1, A2, A3 = g["psi"]
        self.psi = R({0: 0, 45: A1, 90: A2, 135: -A3, 180: 0}[a]) * sg
        self.fwd_family = a <= 90
        n = Vector((math.cos(th), math.sin(th)))                    # travel-left normal
        st = n * (g["a_s"] * abs(math.sin(th)) if self.fwd_family else -g["b_s"] * abs(math.sin(th)))   # stagger ACROSS the travel line
        back = -self.u * g["yc"]                                    # stance centred a little behind the hips along the travel (reach at contact)
        spread = self.u * g["spread"] * math.sin(th)               # lateral travel: lead foot further out, trail foot further back (shallower cross)
        self.c = {"Left": rot2((g["w"], 0.0), self.psi) + st + back + spread, "Right": rot2((-g["w"], 0.0), self.psi) - st + back - spread}
        self.yaw = {"Left": R(7) + self.psi, "Right": R(-7) + self.psi}
        self.sep_n = (self.c["Left"] - self.c["Right"]).dot(n)      # lane separation across the travel line (sign = family)
        self.ph = {"Left": 0.0, "Right": 0.5}
        self.hz = -0.045
        self.events = [{"foot": "Left", "contact": 0.0, "lift": round(self.d, 4)}, {"foot": "Right", "contact": 0.5, "lift": round((0.5 + self.d) % 1.0, 4)}]

    def rolls(self, sd):
        g = self.g; ff = rot2((0.0, -1.0), self.yaw[sd]); f = self.u.dot(ff)
        p0 = -g["heel"] * f if f > 0 else g["ball"] * (-f)        # contact pitch
        p1 = g["toeoff"] * f if f > 0 else g["balloff"] * (-f)    # lift pitch (moving backward the foot also leaves from the ball, heel up)
        return p0, p1, f

    def foot(self, sd, p):
        """(ankle world, yaw, pitch, toe_flat, toe_rel, stance)"""
        g = self.g; d = self.d; ph = self.ph[sd]
        q = (p - ph) % 1.0; k = math.floor(p - ph + 1e-9)
        if q > 1.0 - 1e-9: q = 0.0
        base = self.c[sd]; yaw = self.yaw[sd]; p0, p1, f = self.rolls(sd)
        W0 = self.S * (ph + d / 2 + k) + base
        if q < d:
            s = q / d
            if s < 0.3: pt = p0 * (1 - smooth(s / 0.3))
            elif s < 0.6: pt = 0.0
            else: pt = p1 * smooth((s - 0.6) / 0.4)
            return foot_ankle(W0.x, W0.y, yaw, pt, 0.0, sd), yaw, pt, pt > 0, 0.0, True
        u = (q - d) / (1 - d); e = smooth(u)
        W1 = W0 + self.S
        other = self.c["Left" if sd == "Right" else "Right"]
        away = base - other; nrm = Vector((-self.u.y, self.u.x)); away = nrm * (1.0 if away.dot(nrm) >= 0 else -1.0)
        bul = g["bulge"] * (1.6 if abs(self.u.x) > 0.6 else 1.0)
        P = W0.lerp(W1, e) + away * bul * math.sin(math.pi * u)
        pt = lerp(p1, p0, smooth(u)) - R(6) * math.sin(math.pi * u) ** 2 * max(0.0, f)   # toe-up clearance, zero rate at lift and contact
        lift = g["lift"] * (1.15 if abs(self.u.x) > 0.6 else 1.0)
        z = lift * math.sin(math.pi * u) ** 0.9
        trel = -p1 * (1 - smooth(min(1.0, u / 0.4))) if p1 > 0 else 0.0
        return foot_ankle(P.x, P.y, yaw, pt, z, sd), yaw, pt, False, trel, False

    def spec(self, p, hz=None):
        g = self.g; d = self.d; th = self.theta
        hz = self.hz if hz is None else hz
        s = copyspec(READY)
        B = self.S * p
        cyc = math.cos(2 * math.pi * (p - d / 2))                  # +1 at left mid-stance, -1 at right mid-stance
        lr = (self.c["Left"] - self.c["Right"]); lr = lr.normalized()
        sway = lr * g["sway"] * cyc
        bob = g["bob_sign"] * g["bob"] * math.cos(4 * math.pi * (p - d / 2))
        s["hips_off"] = (B.x + sway.x, B.y + 0.01 + sway.y, hz + bob)
        yaw = HIP_YAW0 + self.psi + g["yaw_osc"] * cyc * math.cos(th)
        lean = R(4) + g["lean_f"] * math.cos(th)
        roll = -g["roll"] * cyc + g["lean_lat"] * math.sin(th)
        s["hips_rot"] = (yaw, lean, roll)
        Dh = qz(yaw) @ qx(lean) @ qy(roll)
        Qc = qz(CHEST_YAW) @ qx(g["chest_lean"] + R(2) * math.cos(th))
        Qrel = Dh.inverted() @ Qc
        sq = Quaternion().slerp(Qrel, 0.7); s["spine_q"] = sq; s["chest_q"] = sq.inverted() @ Qrel
        s["head"] = (0.0, R(-4.4), 0.0); s["head_rel"] = 0.0
        legs = {}
        for sd, sg in SIDES:
            A, yw, pt, tflat, trel, st = self.foot(sd, p)
            pole = qz(0.5 * (yw + yaw - HIP_YAW0)) @ Vector((sg * 0.12, -1, 0.0))
            legs[sd] = {"ankle": Vector(A), "yaw": yw, "pitch": pt, "toe_flat": tflat, "toe_rel": trel, "pole": pole, "stance": st}
        s["legs"] = legs
        return s

    def solve_p(self, p, hz=None):
        sp = world_spec(self.spec(p, hz))
        pose, D, P = solve(sp)
        return pose, D, P, sp

    def tune(self):
        """Highest hips height (<= READY's -0.045) at which no planted (stance) leg over-reaches 1.5 mm and no swing leg 15 mm at any key (KPF per frame)."""
        best = None; self.tune_log = []
        for k in range(0, 51):
            hz = -0.045 - 0.0025 * k; worst = 0.0
            NK = self.N * KPF; wsw = 0.0
            for f in range(NK):
                ws = world_spec(self.spec(f / NK, hz)); _, _, Pw = solve(ws)
                # stance legs: at most REACH_STANCE of full length (a straight knee at heel strike flips the IK knee: measured 69 mm/frame^2 knee kink)
                worst = max([worst] + [max(0.0, (Vector(ws["legs"][sd]["ankle"]) - Pw[S(sd, "Thigh")]).length - REACH_STANCE * (L1 + L2)) for sd in ("Left", "Right") if ws["legs"][sd]["stance"]])
                wsw = max([wsw] + [ws["_over"][sd + "Leg"] for sd in ("Left", "Right") if not ws["legs"][sd]["stance"]])
            self.tune_log.append((round(hz, 4), round(worst, 4), round(wsw, 4)))
            if worst < 0.0005 and wsw < 0.015: best = hz; break
        if best is None: raise RuntimeError("no reachable stance for %s %s" % (self.name, self.tune_log[-3:]))
        self.hz = best
        return best

    def build(self):
        aname = "CanopyScout_" + self.name
        act = bpy.data.actions.get(aname)
        if act: bpy.data.actions.remove(act)
        act = bpy.data.actions.new(aname); act.use_fake_user = True
        arm.animation_data_create(); arm.animation_data.action = act
        prev = {}; over = {"arm": 0.0, "leg_stance": 0.0, "leg_swing": 0.0}
        lr = S("Left", "Ring1"); rp = S("Right", "Pinky2"); NK = self.N * KPF
        for f in range(0, NK + 1):
            pose, D, P, sp = self.solve_p(f / NK)
            for k, v in sp["_over"].items():
                if k.endswith("Arm"): over["arm"] = max(over["arm"], v)
                else:
                    kk = "leg_stance" if sp["legs"][k[:-3]]["stance"] else "leg_swing"; over[kk] = max(over[kk], v)
            q0, l0 = pose[lr]   # same left-ring spread fix as the knife set (READY left hand)
            pose[lr] = ((q0 @ qa(RR[lr].inverted() @ HAND["Left"]["n"], R(L_RING_SPREAD_FIX))).normalized(), l0)
            pose["CC_Base_UpperJaw"] = (Quaternion((0, 0, 1), R(JAW_OPEN)), None)
            q0, l0 = pose[rp]   # knife grip RightHand.Little.2 Stretched reads 1.000005 (inherited from KnifeGrip): open the joint 1 deg so it sits inside -1..1
            pose[rp] = ((q0 @ qa(RR[rp].inverted() @ HAND["Right"]["curl"], R(PINKY2_OPEN))).normalized(), l0)
            for bn, (q, loc) in pose.items():
                pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
                if bn in prev and prev[bn].dot(q) < 0: q = -q
                prev[bn] = q
                pb.rotation_quaternion = q; pb.keyframe_insert("rotation_quaternion", frame=f, group=bn)
                if bn == HIP: pb.location = loc; pb.keyframe_insert("location", frame=f, group=bn)
                else: pb.location = (0, 0, 0)
        for fc in act.fcurves:
            for k in fc.keyframe_points: k.interpolation = "LINEAR"
        act.frame_range = (0, NK); act.use_frame_range = True
        try: act.use_cyclic = True
        except Exception: pass
        act["jam019_loop"] = 1; act["jam019_frames"] = NK; act["jam050_fps"] = FPS * KPF; act["jam050_frames30"] = self.N
        act["jam050_dir_deg"] = DIRS[self.dname]; act["jam050_speed"] = self.g["v"]; act["jam050_hz"] = self.hz
        act["jam050_events"] = json.dumps(self.events)
        return act, over

class IdleClip(Clip):
    """StrafeIdle: READY stance on the walk lanes, in place, gentle breathing (centre of the 2D blend)."""
    def __init__(self):
        Clip.__init__(self, "Walk", "Fwd"); self.name = "StrafeIdle"; self.N = 48; self.T = self.N / FPS; self.S = Vector((0.0, 0.0)); self.V = Vector((0.0, 0.0))
        self.events = []
    def foot(self, sd, p):
        c = self.c[sd]; yaw = self.yaw[sd]
        return foot_ankle(c.x, c.y + (0.03 if sd == "Right" else -0.02), yaw, 0.0, 0.0, sd), yaw, 0.0, False, 0.0, True
    def spec(self, p, hz=None):
        s = Clip.spec(self, 0.0, hz)
        br = math.sin(2 * math.pi * p)
        s["hips_off"] = (0.006 * math.sin(2 * math.pi * p), 0.01, (self.hz if hz is None else hz) + 0.004 * br)
        s["hips_rot"] = (HIP_YAW0, R(4), 0.0)
        Dh = qz(HIP_YAW0) @ qx(R(4)); Qc = qz(CHEST_YAW) @ qx(self.g["chest_lean"] + R(2) + R(0.8) * br)
        Qrel = Dh.inverted() @ Qc; sq = Quaternion().slerp(Qrel, 0.7); s["spine_q"] = sq; s["chest_q"] = sq.inverted() @ Qrel
        return s

# ---------------- metrics ----------------
FOOTV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
LEGV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Calf", "Knee", "Foot", "Toe", "ThighTwist02")) for d in DOM]) for s in ("Left", "Right")}
def body_yaw():
    pb = arm.pose.bones; M = arm.matrix_world
    h = (M @ pb[S("Left", "Thigh")].head) - (M @ pb[S("Right", "Thigh")].head)
    s_ = (M @ pb[S("Left", "Upperarm")].head) - (M @ pb[S("Right", "Upperarm")].head)
    return math.degrees(math.atan2(h.y, h.x)), math.degrees(math.atan2(s_.y, s_.x))   # 0 = square (left = +X); + = turned left

def min_dist(A, Bv):
    kd = kdtree.KDTree(len(Bv))
    for i, p in enumerate(Bv): kd.insert(p, i)
    kd.balance()
    return min(kd.find(p)[2] for p in A[::2])

def metrics(clip, act):
    sc = bpy.context.scene; arm.animation_data.action = act; N = clip.N
    Ps, rots, coms, yaws = [], [], [], []
    for f in range(N + 1):
        sc.frame_set(f * KPF); vl.update(); Ps.append(eval_mesh_world())
        rots.append({pb.name: (arm.matrix_world.to_quaternion() @ pb.matrix.to_quaternion()) for pb in arm.pose.bones})
        coms.append(com_from_pose()); yaws.append(body_yaw())
    S3 = np.array([clip.S.x, clip.S.y, 0.0])
    seam = float(np.abs(Ps[N] - (Ps[0] + S3)).max())
    # second difference across the seam (velocity continuity) vs the largest inside the clip
    acc = lambda a, b, c: float(np.abs(a - 2 * b + c).max())
    seam_acc = acc(Ps[1] + S3, Ps[N], Ps[N - 1])
    in_acc = max(acc(Ps[f + 1], Ps[f], Ps[f - 1]) for f in range(1, N))
    # planted-foot slide: sole contact verts (z < sole + 1.2 cm in both frames), world displacement per frame
    slide = {}; worst = (0.0, None)
    for sd in ("Left", "Right"):
        m = FOOTV[sd]; mx = 0.0
        for f in range(N):
            if not (clip.foot(sd, f / N)[5] and clip.foot(sd, (f + 1) / N)[5]): continue   # authored stance in both frames
            a, b = Ps[f][m], Ps[f + 1][m]
            cnt = (a[:, 2] < SOLE_Z + 0.004) & (b[:, 2] < SOLE_Z + 0.004)     # verts touching the floor (rolling sole verts lift off at once)
            if cnt.sum() < 3: continue
            dd = np.linalg.norm((b[cnt] - a[cnt])[:, :2], axis=1)
            v = float(np.median(dd)); mm = float(np.percentile(dd, 95))
            mx = max(mx, mm)
            if v > worst[0]: worst = (v, (sd, f))
        slide[sd] = round(mx * 1000, 2)
    # clearances: feet vs feet, lower legs (calf/knee/foot/lower thigh) vs the other lower leg; floor
    fclr = (1e9, None); lclr = (1e9, None)
    for f in range(N):
        df = min_dist(Ps[f][FOOTV["Left"]], Ps[f][FOOTV["Right"]])
        if df < fclr[0]: fclr = (df, f)
        dl = min_dist(Ps[f][LEGV["Left"]], Ps[f][LEGV["Right"]])
        if dl < lclr[0]: lclr = (dl, f)
    minz = min(float(P[FOOTV["Left"] | FOOTV["Right"], 2].min()) for P in Ps)
    pen = {}
    for sd in ("Left", "Right"):
        zs = [float(P[FOOTV[sd], 2].min()) for P in Ps[:N]]; f = int(np.argmin(zs)); i = np.where(FOOTV[sd])[0][int(np.argmin(Ps[f][FOOTV[sd], 2]))]
        pen[sd] = [round(zs[f] * 1000, 2), f, bool(clip.foot(sd, f / N)[5]), round(math.degrees(clip.foot(sd, f / N)[2]), 1), DOM[i], [round(float(x), 3) for x in RCO[i] - np.array(HEAD[S(sd, "Foot")])]]
    # bone rotation steps (world)
    steps = {}
    for f in range(N):
        for bn, q in rots[f].items():
            q2 = rots[f + 1][bn]; ang = math.degrees(2 * math.acos(min(1.0, abs(q.dot(q2)))))
            if ang > steps.get(bn, (0, 0))[0]: steps[bn] = (round(ang, 2), f)
    worst_b = sorted(steps.items(), key=lambda kv: -kv[1][0])[:5]
    # root (COM) travel over the loop
    dc = coms[N] - coms[0]; dist = math.hypot(dc.x, dc.y)
    ang = math.degrees(math.atan2(dc.x, -dc.y)) if dist > 1e-6 else 0.0      # + = toward the character's left (same as DIRS)
    err = (ang - DIRS[clip.dname] + 180) % 360 - 180 if dist > 1e-6 else 0.0
    # COM lateral wobble about the straight line
    wob = 0.0
    if dist > 1e-6:
        uu = Vector((dc.x, dc.y)).normalized(); nn = Vector((-uu.y, uu.x))
        wob = max(abs((Vector((c.x, c.y)) - Vector((coms[0].x, coms[0].y))).dot(nn)) for c in coms)
    hy = [y[0] for y in yaws]; sy = [y[1] for y in yaws]
    return {"frames": N, "len_s": round(N / FPS, 4), "hz": round(clip.hz, 4), "sep_n_m": round(clip.sep_n, 3), "psi_deg": round(math.degrees(clip.psi), 1),
            "com_dist_m": round(dist, 4), "speed_mps": round(dist / clip.T, 4) if clip.T > 0 else 0.0, "dir_deg": round(ang, 2), "dir_err_deg": round(err, 2),
            "com_lateral_wobble_m": round(wob, 4),
            "seam_pos_mm": round(seam * 1000, 3), "seam_accel_mm": round(seam_acc * 1000, 2), "interior_accel_max_mm": round(in_acc * 1000, 2),
            "planted_slide_p95_mm_per_frame": slide, "worst_median_slide": [round(worst[0] * 1000, 3), worst[1]],
            "foot_clearance_min_cm": [round(fclr[0] * 100, 2), fclr[1]], "lowerleg_clearance_min_cm": [round(lclr[0] * 100, 2), lclr[1]],
            "foot_min_z_mm": round(minz * 1000, 2), "foot_min_z_detail": pen, "worst_bone_step_deg": worst_b,
            "hips_yaw_deg": [round(min(hy), 1), round(max(hy), 1)], "shoulder_yaw_deg": [round(min(sy), 1), round(max(sy), 1)], "events": clip.events}

# ---------------- review sheets: rows = front, side (follow the hips), feet from above (whole loop, ankle trail + footprints) ----------------
def review(clips, out_dir):
    sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
    import bx_review
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"; sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
    sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
    sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
    mesh.color = (0.85, 0.80, 0.72, 1)
    _rg = bpy.data.objects.get("CSA_RopeGuide")
    if _rg: _rg.hide_render = True
    kob = knife_object() if "knife_object" in globals() else None
    def box(name, loc, dim, col, rotz=0.0):
        bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = name; o.dimensions = dim; o.color = col; o.rotation_euler.z = rotz; return o
    box("FLOOR", (0, 0, -0.012), (12.0, 12.0, 0.02), (0.30, 0.33, 0.36, 1))
    for i in range(-30, 31):
        box("GX%d" % i, (0, i * 0.1, -0.0015), (6.0, 0.004 if i else 0.01, 0.002), (0.45, 0.48, 0.52, 1) if i % 5 else (0.9, 0.2, 0.15, 1))
        box("GY%d" % i, (i * 0.1, 0, -0.0015), (0.004 if i else 0.01, 6.0, 0.002), (0.45, 0.48, 0.52, 1) if i % 5 else (0.2, 0.5, 0.95, 1))
    cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"
    VIEWS = {"front": Vector((0, -1, 0.05)), "side": Vector((-1, 0, 0.05)), "feet": Vector((0.0, 0.0001, 1))}
    out = {}
    for c in clips:
        act = bpy.data.actions["CanopyScout_" + c.name]; arm.animation_data.action = act
        marks = []
        cols = {"Left": (0.2, 0.5, 0.95), "Right": (0.95, 0.3, 0.2)}
        for f in range(c.N + 1):          # ankle trail: dark = planted, bright = swing; footprint boxes at each contact
            for sd in ("Left", "Right"):
                A, yw, pt, tf, tr, st = c.foot(sd, f / c.N)
                col = tuple(v * (0.45 if st else 1.0) for v in cols[sd]) + (1,)
                marks.append(box("TR_%s%d" % (sd, f), (A.x, A.y, 0.002), (0.035, 0.035, 0.002), col, yw))
        mid = c.S * 0.5
        frames = sorted(set(int(round(c.N * k / 8)) for k in range(8)))
        paths, labels = [], []
        for v in ("front", "side", "feet"):
            for f in frames:
                sc.frame_set(f * KPF)
                d = VIEWS[v].normalized()
                hip = arm.matrix_world @ arm.pose.bones[HIP].head
                if v == "feet":
                    ctr = Vector((mid.x, mid.y, 0.0)); cam.data.ortho_scale = max(1.3, c.S.length + 0.6)
                    cam.data.clip_start, cam.data.clip_end = 8.0 - 0.30, 8.2      # only geometry below 0.30 m
                else:
                    ctr = Vector((hip.x, hip.y, 0.85)); cam.data.ortho_scale = 2.0; cam.data.clip_start, cam.data.clip_end = 0.1, 30
                cam.location = ctr + d * 8.0
                cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
                sc.render.resolution_x = sc.render.resolution_y = 230
                p = os.path.join(out_dir, "_%s_%s_f%02d.png" % (c.name, v, f)); sc.render.filepath = p
                bpy.ops.render.render(write_still=True); paths.append(p); labels.append("%s f%d p%.2f" % (v, f, f / c.N))
        sheet = bx_review._tile(paths, 3, len(frames), os.path.join(out_dir, "CanopyScout_%s_sheet.png" % c.name), labels)
        for p in paths: os.remove(p)
        for m in marks: bpy.data.objects.remove(m, do_unlink=True)
        out[c.name] = {"sheet": sheet, "frames": frames}
    return out

def export(clips):
    """One FBX per clip (armature only), csa_export.py settings; the scene runs at 30*KPF fps for the bake so Unity imports 60 Hz keys."""
    OUT = "/Users/lewis/Documents/GameJam2026/Assets/_Game/Art/Animations/CanopyScout"
    sc = bpy.context.scene; fps0 = sc.render.fps
    for o in bpy.data.objects: o.select_set(False)
    arm.hide_set(False); arm.select_set(True); vl.objects.active = arm
    res = {}
    try:
        sc.render.fps = FPS * KPF
        for c in clips:
            act = bpy.data.actions["CanopyScout_" + c.name]; arm.animation_data.action = act
            n = int(act["jam019_frames"]); sc.frame_start, sc.frame_end = 0, n
            fp = os.path.join(OUT, "CanopyScout_%s.fbx" % c.name); sc.name = c.name
            bpy.ops.export_scene.fbx(filepath=fp, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False,
                                     use_armature_deform_only=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                                     bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
            res[c.name] = {"bytes": os.path.getsize(fp), "keys": n + 1, "fps": sc.render.fps}
    finally:
        sc.render.fps = fps0; sc.name = "Scene"; arm.animation_data.action = bpy.data.actions["CanopyScout_Idle"]; sc.frame_start, sc.frame_end = 0, 90
    return res

if __name__ == "__main__" or True:
    ALL = [Clip(gt, dn) for gt in ("Walk", "Run") for dn in DIRS] + [IdleClip()]
    want = [a for a in ARGS if not a.startswith("-") and a.startswith("Strafe")]
    sel = [c for c in ALL if not want or c.name in want]
    REP = {"pivots": {sd: {k: [round(x, 4) for x in v] for k, v in PIV[sd].items()} for sd in PIV}}; MET = {}
    for c in sel:
        c.tune() if not isinstance(c, IdleClip) else None
        if isinstance(c, IdleClip): c.hz = -0.045
        act, over = c.build()
        REP[c.name] = {"frames": c.N, "hz": round(c.hz, 4), "sep_n": round(c.sep_n, 3), "overreach_m": {k: round(v, 4) for k, v in over.items()}}
        if "--metrics" in ARGS: MET[c.name] = metrics(c, act); REP[c.name]["metrics"] = {k: v for k, v in MET[c.name].items() if k not in ("events",)}
    if "--metrics" in ARGS:
        out = _opt("--metrics"); os.makedirs(os.path.dirname(out), exist_ok=True); json.dump(MET, open(out, "w"), indent=1, default=str)
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py", "csa_knife.py", "csa_strafe.py"):
        p = os.path.join(BUILD, t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    if "--export" in ARGS: REP["export"] = export(sel)
    if "--review" in ARGS:   # after the save: the review scene objects are never written to the .blend
        REP["review"] = review([c for c in sel], _opt("--review"))
    print("RESULT " + json.dumps(REP, default=str))
