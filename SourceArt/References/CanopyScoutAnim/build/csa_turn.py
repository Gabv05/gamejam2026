# JAM-047: Canopy Scout turn-in-place step clips TurnL45/R45, TurnL90/R90, TurnL180/R180 (one shot, 30 fps, root-motion yaw).
# Each clip starts at CanopyScout_Idle f0 and ends at the same pose rotated by the turn angle about the vertical axis through the Idle
# centre of mass (so the net COM/root translation is zero). The yaw lives in the hip rotation (like csa_catchturn.py), which Unity's
# humanoid body orientation turns into root-motion yaw when Root Transform Rotation is NOT baked into the pose.
# Feet are authored in WORLD space (armature space): a planted foot keeps its exact ankle position, yaw and pitch (0 slide by construction);
# a step = optional heel rise about the ball (ball stays planted), swing (arc, yaw), flat landing. The body frame is solved with the shared
# csa_solver and then rotated by the body yaw PSI(f) about the Idle COM; the leg targets are converted into the body frame before the solve.
# Plans (lead = foot on the turn side):  45: lead step + small trail tidy-up step.  90: lead step to its final spot (trail heel already rising),
# trail step.  180: lead pivot step back/open, trail cross step in front to its final spot, lead settle step (rotating about the centre swaps
# the feet's sides, so the lead foot cannot reach its final spot while the trail foot still stands on it).
# Upper body stays calm: arms keep the Idle f0 pose (right arm = knife arm) with a tiny inertial sway; chest and head lead the turn.
# R clips mirror the leg plan (lead/trail swap, x mirrored, yaw sign flipped); arms are NOT mirrored (the knife stays in the right hand).
# Run: Blender -b SourceArt/Blender/CanopyScoutAnim.blend --factory-startup --python-exit-code 1 -P csa_turn.py -- [Clip ...] [--nosave] [--metrics OUT.json]
import bpy, sys, os, math, json
src = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_batches.py").read().rsplit('\nif __name__ == "__main__"', 1)[0]
exec(src)
import numpy as np
from mathutils import Vector, Quaternion, kdtree
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def _opt(k, d=None): return ARGS[ARGS.index(k) + 1] if k in ARGS else d

# ---- solver extension (local to this script): optional per-leg knee pole vector lg["pole"] (body frame); absent = shared behaviour ----
_ssrc = open("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build/csa_solver.py").read()
_old = 'pole = Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0))).normalized()'
assert _old in _ssrc
_new = 'pole = (Vector(lg["pole"]) if lg.get("pole") is not None else Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0)))).normalized()'
_fn = _ssrc[_ssrc.index("def solve(spec):"):_ssrc.index("# centre of mass from segment")].replace(_old, _new)
exec(_fn, K.__dict__)
solve = K.solve

prepare()
IDLE0 = idle_spec(0.0)
JAW_OPEN = float(_opt('--jaw', '0.8'))
HR = R(22)            # heel rise before a step (pivot about the ball, ball stays planted)

def monotone(keys, f):
    """Fritsch-Carlson monotone cubic through (x, y) keys, flat ends."""
    xs = [k[0] for k in keys]; ys = [k[1] for k in keys]; n = len(xs)
    if f <= xs[0]: return ys[0]
    if f >= xs[-1]: return ys[-1]
    d = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(n - 1)]
    m = [0.0] * n
    for i in range(1, n - 1):
        m[i] = 0.0 if d[i - 1] * d[i] <= 0 else 3 * (xs[i + 1] - xs[i - 1]) / ((2 * xs[i + 1] - xs[i] - xs[i - 1]) / d[i - 1] + (xs[i + 1] + xs[i] - 2 * xs[i - 1]) / d[i])
    for i in range(n - 1):
        if xs[i] <= f <= xs[i + 1]:
            h = xs[i + 1] - xs[i]; t = (f - xs[i]) / h
            h00 = 2*t**3 - 3*t**2 + 1; h10 = t**3 - 2*t**2 + t; h01 = -2*t**3 + 3*t**2; h11 = t**3 - t**2
            return h00 * ys[i] + h10 * h * m[i] + h01 * ys[i + 1] + h11 * h * m[i + 1]

# ---------------- Idle reference (world) ----------------
def idle_com():
    apply_pose(solve(lerp_spec(IDLE0, IDLE0, 0.0))[0]); vl.update(); return com_from_pose()
C0 = None
FOOT0 = {}
for _sd in ("Left", "Right"):
    _lg = IDLE0["legs"][_sd]
    FOOT0[_sd] = (Vector(_lg["ankle"]).x, Vector(_lg["ankle"]).y, _lg.get("yaw", 0.0))   # flat foot: ankle xy = contact reference

def rot_about(p, ang, c):
    q = qz(ang); v = q @ Vector((p[0] - c.x, p[1] - c.y, 0.0)); return (c.x + v.x, c.y + v.y)

def foot_ankle(x, y, yaw, pitch, z=0.0):
    """World ankle for a foot whose flat-reference ankle is (x, y); pitch > 0 = heel up about the ball, < 0 = toe up about the heel."""
    qy_ = qz(yaw); flat = Vector((x, y, ANK_H + z))
    off = BALL if pitch >= 0 else HEEL
    piv = flat + qy_ @ off
    return piv - qy_ @ qx(pitch) @ off

# ---------------- plans ----------------
# step: (foot, heel_start, lift, land, target, lift_height, bulge) ; target = "final" or (dx, dy, dyaw_deg) in the START frame relative to the
# foot's idle spot, x given for the LEFT-turn version (mirrored for R). bulge = sideways arc of the swing path (m, + = toward the start-frame front).
PLANS = {
    45:  dict(N=21, psi=[(0, 0.0), (2, 0.02), (6, 0.25), (10, 0.62), (14, 0.88), (17, 0.98), (19, 1.0)],
              steps=[("lead", 2, 4, 11, "final", 0.065, 0.0), ("trail", 11, 13, 18, "final", 0.04, 0.0)],
              w=[(0, 0.5), (4, 0.12), (11, 0.15), (13, 0.85), (18, 0.82), (21, 0.5)]),
    90:  dict(N=27, psi=[(0, 0.0), (2, 0.02), (7, 0.27), (12, 0.6), (17, 0.86), (21, 0.97), (24, 1.0)],
              steps=[("lead", 2, 4, 12, "final", 0.08, 0.0), ("trail", 7, 14, 22, "final", 0.08, 0.0)],
              w=[(0, 0.5), (4, 0.12), (12, 0.2), (14, 0.88), (22, 0.82), (27, 0.5)]),
    180: dict(N=33, psi=[(0, 0.0), (2, 0.02), (7, 0.22), (12, 0.47), (17, 0.72), (22, 0.92), (26, 0.98), (30, 1.0)],
              steps=[("lead", 2, 4, 12, (-0.13, 0.22, 110.0), 0.09, 0.0), ("trail", 10, 13, 24, "final", 0.09, 0.07),
                     ("lead", 24, 26, 31, "final", 0.05, 0.0)],
              w=[(0, 0.5), (4, 0.12), (12, 0.2), (13, 0.85), (24, 0.8), (26, 0.15), (31, 0.2), (33, 0.5)]),
}
SHIFT_K = 0.42      # fraction of the way the hips travel toward the support foot
SHIFT_MAX = 0.075
DROP = {45: 0.012, 90: 0.02, 180: 0.028}   # knees soften while stepping

class Clip:
    def __init__(self, ang, turn):
        self.ang, self.turn = ang, turn
        self.name = "Turn%s%d" % ("L" if turn > 0 else "R", ang)
        P = PLANS[ang]; self.N = P["N"]; self.theta = R(ang) * turn
        self.lead = "Left" if turn > 0 else "Right"; self.trail = "Right" if turn > 0 else "Left"
        # resolve each foot's placement timeline
        self.tl = {sd: [] for sd in ("Left", "Right")}
        cur = {sd: FOOT0[sd] for sd in ("Left", "Right")}
        for role, th, tlf, tld, tgt, h, bulge in P["steps"]:
            sd = self.lead if role == "lead" else self.trail
            x0, y0, yw0 = FOOT0[sd]
            if tgt == "final":
                fx, fy = rot_about((x0, y0), self.theta, C0); fyaw = yw0 + self.theta
            else:
                dx, dy, dyaw = tgt
                fx, fy, fyaw = x0 + dx * turn, y0 + dy, yw0 + R(dyaw) * turn
            self.tl[sd].append(dict(th=th, tl=tlf, td=tld, p0=cur[sd], p1=(fx, fy, fyaw), h=h, bulge=bulge))
            cur[sd] = (fx, fy, fyaw)
        self.wk = [(f, (v if turn > 0 else 1.0 - v)) for f, v in P["w"]]   # weight on the LEFT foot
        self.events = []
        for sd in ("Left", "Right"):
            for s in self.tl[sd]: self.events.append({"foot": sd, "heel": s["th"], "lift": s["tl"], "plant": s["td"]})
        self.events.sort(key=lambda e: e["lift"])

    def psi(self, f): return self.theta * monotone(PLANS[self.ang]["psi"], f)

    def foot(self, sd, f):
        """(ankle world, yaw, pitch, toe_rel, z, down)"""
        x, y, yw = FOOT0[sd]
        for s in self.tl[sd]:
            if f < s["th"]: break
            x0, y0, yw0 = s["p0"]; x1, y1, yw1 = s["p1"]
            if f < s["tl"]:      # heel rise, ball planted
                pt = HR * smooth((f - s["th"]) / max(1e-6, s["tl"] - s["th"]))
                return foot_ankle(x0, y0, yw0, pt), yw0, pt, -pt, 0.0, True
            if f < s["td"]:      # swing
                u = (f - s["tl"]) / (s["td"] - s["tl"]); e = smooth(u)
                p0pitch = HR if s["th"] < s["tl"] else 0.0
                fwd0 = qz(yw0) @ Vector((0, -1, 0))
                px = lerp(x0, x1, e) + fwd0.x * s["bulge"] * math.sin(math.pi * u)
                py = lerp(y0, y1, e) + fwd0.y * s["bulge"] * math.sin(math.pi * u)
                yw = lerp(yw0, yw1, 0.5 * u + 0.5 * smooth(u))   # near-constant swivel rate in the air (big cross steps)
                pt = p0pitch * (1 - smooth(min(1.0, u / 0.55))) + R(-4) * math.sin(math.pi * min(1.0, u / 0.9))
                z = s["h"] * math.sin(math.pi * u) ** 1.2
                trel = -pt * (1 - smooth(min(1.0, u / 0.4)))
                return foot_ankle(px, py, yw, pt, z), yw, pt, trel, z, False
            x, y, yw = x1, y1, yw1
        return foot_ankle(x, y, yw, 0.0), yw, 0.0, 0.0, 0.0, True

    def spec(self, f):
        psi = self.psi(f); s = lerp_spec(IDLE0, IDLE0, 0.0)
        # weight shift (world), into the body frame
        wl = monotone(self.wk, f)
        fl = self.foot("Left", f)[0]; fr = self.foot("Right", f)[0]
        sup = Vector((wl * fl.x + (1 - wl) * fr.x, wl * fl.y + (1 - wl) * fr.y, 0.0))
        midL = rot_about(FOOT0["Left"][:2], psi, C0); midR = rot_about(FOOT0["Right"][:2], psi, C0)
        mid = Vector(((midL[0] + midR[0]) / 2, (midL[1] + midR[1]) / 2, 0.0))
        dw = (sup - mid) * SHIFT_K
        if dw.length > SHIFT_MAX: dw = dw.normalized() * SHIFT_MAX
        stepping = monotone([(0, 0.0), (3, 1.0), (self.N - 6, 1.0), (self.N - 1, 0.0)], f)
        db = qz(-psi) @ dw
        ho = Vector(s["hips_off"]); s["hips_off"] = (ho.x + db.x, ho.y + db.y, ho.z - DROP[self.ang] * stepping)
        # lead: chest and head look into the turn ahead of the hips
        env = smooth(f / 7.0)                                  # leads fade in from the exact Idle f0 pose
        ahead = (self.psi(f + 3) - psi) * env; look = (self.psi(f + 6) - psi) * env
        ahead = R(14) * math.tanh(ahead / R(14)); look = R(28) * math.tanh(look / R(28))   # calm upper body: capped, soft
        vel = env * (self.psi(f + 1) - self.psi(f - 1)) / 2.0 / max(1e-6, abs(self.theta) / self.N)   # ~0..1.6 normalised angular speed
        sp, ch, hd = s["spine"], s["chest"], s["head"]
        s["spine"] = (sp[0] + 0.25 * ahead, sp[1], sp[2]); s["chest"] = (ch[0] + 0.45 * ahead, ch[1], ch[2])
        s["head"] = (hd[0] + 0.85 * look, hd[1] - R(3) * stepping, hd[2])
        # arms: Idle f0 + small inertial lag (turning left, the left arm drifts forward, the right back); knife arm (right) half as much
        sgn = 1.0 if self.turn > 0 else -1.0
        aL, aR = dict(s["arms"]["Left"]), dict(s["arms"]["Right"])
        aL["swing"] = aL["swing"] + sgn * R(5) * vel; aR["swing"] = aR["swing"] - sgn * R(2.5) * vel
        aL["abd"] = aL["abd"] + R(2) * vel * stepping; aR["abd"] = aR["abd"] + R(1.5) * vel * stepping
        s["arms"] = {"Left": aL, "Right": aR}
        # legs (world -> body frame)
        qi = qz(-psi); c3 = Vector((C0.x, C0.y, 0.0))
        legs = {}
        for sd, sg in SIDES:
            A, yw, pt, trel, z, down = self.foot(sd, f)
            rel = (yw - FOOT0[sd][2]) - psi                    # foot yaw relative to the body: knee splits the difference
            pole_b = qz(0.5 * rel) @ Vector((sg * IDLE0["legs"][sd].get("knee_out", 0.12), -1, 0.0))
            legs[sd] = {"ankle": qi @ (A - c3) + c3, "yaw": yw - psi, "pitch": pt, "toe_flat": False, "toe_rel": trel, "pole": pole_b, "stance": down}
        s["legs"] = legs
        return s, psi

    def solve_world(self, f):
        spec, psi = self.spec(f)
        pose, D, P = solve(spec)
        q = qz(psi); par = PARENT[HIP]; c3 = Vector((C0.x, C0.y, 0.0)); sh = c3 - q @ c3
        Dh = q @ D[HIP]; Ph = q @ P[HIP] + sh
        Q = D[par].inverted() @ Dh
        pose[HIP] = ((RR[HIP].inverted() @ Q @ RR[HIP]).normalized(), RR[HIP].inverted() @ (Ph - HEAD[HIP]))
        Dw = {k: (v if k == par else q @ v) for k, v in D.items()}
        Pw = {k: (v if k == par else q @ v + sh) for k, v in P.items()}
        return pose, Dw, Pw, spec

    def build(self):
        aname = "CanopyScout_" + self.name
        act = bpy.data.actions.get(aname)
        if act: bpy.data.actions.remove(act)
        act = bpy.data.actions.new(aname); act.use_fake_user = True
        arm.animation_data_create(); arm.animation_data.action = act
        prev = {}; over = 0.0
        for f in range(0, self.N + 1):
            pose, _, _, spec = self.solve_world(f)
            # The rig's rest jaw reads Jaw Close 1.029 on the Unity avatar (every CanopyScout clip, Idle included): open the mapped jaw bone 0.8 deg (muscle about -0.1 per deg) about its
            # bone-local Z so the muscle stays inside -1..1. Invisible against Idle.
            pose["CC_Base_UpperJaw"] = (Quaternion((0, 0, 1), R(JAW_OPEN)), None)   # Unity humanoid Jaw = CC_Base_UpperJaw
            over = max([over] + list(spec["_over"].values()))
            for bn, (q, loc) in pose.items():
                pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
                if bn in prev and prev[bn].dot(q) < 0: q = -q
                prev[bn] = q
                pb.rotation_quaternion = q; pb.keyframe_insert("rotation_quaternion", frame=f, group=bn)
                if bn == HIP: pb.location = loc; pb.keyframe_insert("location", frame=f, group=bn)
                else: pb.location = (0, 0, 0)
        for fc in act.fcurves:
            for k in fc.keyframe_points: k.interpolation = "LINEAR"
        act.frame_range = (0, self.N); act.use_frame_range = True
        try: act.use_cyclic = False
        except Exception: pass
        act["jam019_loop"] = 0; act["jam019_frames"] = self.N
        act["jam047_turn_deg"] = math.degrees(self.theta)
        act["jam047_events"] = json.dumps(self.events)
        act["jam047_psi_deg"] = json.dumps([round(math.degrees(self.psi(f)), 2) for f in range(self.N + 1)])
        return act, over


# ---------------- metrics ----------------
FOOTV = {s: np.array([("_%s_" % s[0] in d) and any(k in d for k in ("Foot", "Toe")) for d in DOM]) for s in ("Left", "Right")}
def body_yaw(D_or_none=None):
    pb = arm.pose.bones; M = arm.matrix_world
    h = (M @ pb[S("Left", "Thigh")].head) - (M @ pb[S("Right", "Thigh")].head)
    s_ = (M @ pb[S("Left", "Upperarm")].head) - (M @ pb[S("Right", "Upperarm")].head)
    v = h.normalized() + s_.normalized()
    return math.atan2(v.y, v.x)    # lateral axis angle (rest = 0: left = +X)

def metrics(clip, act):
    sc = bpy.context.scene; arm.animation_data.action = act; N = clip.N
    Ps, rots, yaws, coms = [], [], [], []
    for f in range(N + 1):
        sc.frame_set(f); vl.update(); Ps.append(eval_mesh_world())
        rots.append({pb.name: (arm.matrix_world.to_quaternion() @ pb.matrix.to_quaternion()) for pb in arm.pose.bones})
        yaws.append(body_yaw()); coms.append(com_from_pose())
    # idle reference rotated
    ia = bpy.data.actions["CanopyScout_Idle"]; arm.animation_data.action = ia; sc.frame_set(0); vl.update(); PI = eval_mesh_world()
    arm.animation_data.action = act
    c = np.array([C0.x, C0.y, 0.0]); th = clip.theta
    Rm = np.array([[math.cos(th), -math.sin(th), 0], [math.sin(th), math.cos(th), 0], [0, 0, 1]])
    PIr = (PI - c) @ Rm.T + c
    # foot slide while down: contact verts (z < sole + 1.2 cm) in consecutive frames
    slide = {}; worst = (0.0, None)
    for sd in ("Left", "Right"):
        m = FOOTV[sd]; mx = 0.0
        for f in range(N):
            a, b = Ps[f][m], Ps[f + 1][m]
            cnt = (a[:, 2] < SOLE_Z + 0.012) & (b[:, 2] < SOLE_Z + 0.012)
            if cnt.sum() < 5: continue
            d = np.linalg.norm((b[cnt] - a[cnt])[:, :2], axis=1)
            v = float(np.median(d)); mm = float(d.max())
            if mm > mx: mx = mm
            if v > worst[0]: worst = (v, (sd, f))
        slide[sd] = round(mx * 1000, 2)
    # foot-to-foot clearance and floor
    clr = 1e9; clr_f = None
    for f in range(N + 1):
        L = Ps[f][FOOTV["Left"]]; Rr = Ps[f][FOOTV["Right"]]
        kd = kdtree.KDTree(len(Rr))
        for i, p in enumerate(Rr): kd.insert(p, i)
        kd.balance()
        dmin = min(kd.find(p)[2] for p in L[::3])
        if dmin < clr: clr, clr_f = dmin, f
    minz = min(float(P[FOOTV["Left"] | FOOTV["Right"], 2].min()) for P in Ps)
    # per-frame bone rotation step (world), worst bones
    steps = {}
    for f in range(N):
        for bn, q in rots[f].items():
            q2 = rots[f + 1][bn]; ang = math.degrees(2 * math.acos(min(1.0, abs(q.dot(q2)))))
            if ang > steps.get(bn, (0, 0))[0]: steps[bn] = (round(ang, 2), f)
    psi_rel = lambda bn: None
    worst_b = sorted(steps.items(), key=lambda kv: -kv[1][0])[:6]
    worst_local = sorted(((bn, v) for bn, v in steps.items() if not bn.startswith("CC_Base_Hip") and "Twist" not in bn), key=lambda kv: -kv[1][0])[:6]
    acc = [float(np.abs(Ps[f + 1] - 2 * Ps[f] + Ps[f - 1]).max()) for f in range(1, N)]
    dyaw = math.degrees(yaws[-1] - yaws[0]); dyaw = (dyaw + 180) % 360 - 180 if abs(clip.ang) != 180 else dyaw
    return {"frames": N, "len_s": round(N / FPS, 4), "target_deg": round(math.degrees(th), 1),
            "body_yaw_deg_end_minus_start": round(math.degrees(math.atan2(math.sin(yaws[-1] - yaws[0]), math.cos(yaws[-1] - yaws[0]))), 2),
            "body_yaw_curve_deg": [round(math.degrees(math.atan2(math.sin(y - yaws[0]), math.cos(y - yaws[0]))), 1) for y in yaws],
            "com_net_xy_m": round(math.hypot(coms[-1].x - coms[0].x, coms[-1].y - coms[0].y), 4),
            "com_max_dev_xy_m": round(max(math.hypot(cc.x - coms[0].x, cc.y - coms[0].y) for cc in coms), 4),
            "start_vs_idle0_mm": round(float(np.abs(Ps[0] - PI).max()) * 1000, 3),
            "end_vs_idle0_rotated_mm": round(float(np.abs(Ps[N] - PIr).max()) * 1000, 3),
            "foot_slide_max_mm_while_down": slide, "worst_median_slide": [round(worst[0] * 1000, 2), worst[1]],
            "foot_clearance_min_cm": [round(clr * 100, 2), clr_f], "foot_min_z_mm": round(minz * 1000, 2),
            "max_vertex_accel_mm": round(max(acc) * 1000, 1),
            "worst_bone_step_deg": worst_b, "worst_bone_step_deg_excl_hip": worst_local,
            "events": clip.events}

# ---------------- review sheet: rows = front (fixed camera on the Idle COM), three-quarter, feet from above (clipped at knee height) ----------------
def review(clips, out_dir):
    sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
    import bx_review
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"; sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
    sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
    sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
    mesh.color = (0.85, 0.80, 0.72, 1)
    def box(name, loc, dim, col, rotz=0.0):
        bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = name; o.dimensions = dim; o.color = col; o.rotation_euler.z = rotz; return o
    _rg = bpy.data.objects.get("CSA_RopeGuide")
    if _rg: _rg.hide_render = True
    box("FLOOR", (0, 0, -0.012), (8.0, 8.0, 0.02), (0.30, 0.33, 0.36, 1))
    box("FWD", (0, -0.42, 0.0), (0.012, 0.16, 0.003), (0.95, 0.8, 0.2, 1))   # start-facing cue (yellow bar in front of the start position, -Y)
    for i in range(-10, 11):
        box("GX%d" % i, (0, i * 0.1, -0.0015), (2.0, 0.004 if i else 0.01, 0.002), (0.45, 0.48, 0.52, 1) if i else (0.9, 0.2, 0.15, 1))
        box("GY%d" % i, (i * 0.1, 0, -0.0015), (0.004 if i else 0.01, 2.0, 0.002), (0.45, 0.48, 0.52, 1) if i else (0.2, 0.5, 0.95, 1))
    cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"
    DIRS = {"front": Vector((0, -1, 0.05)), "threeq": Vector((-0.8, -1, 0.45)), "feet": Vector((0.0, 0.0001, 1))}
    out = {}
    for c in clips:
        act = bpy.data.actions["CanopyScout_" + c.name]; arm.animation_data.action = act
        marks = []
        for sd, col in (("Left", (0.2, 0.5, 0.95, 1)), ("Right", (0.95, 0.3, 0.2, 1))):   # footprints: start (dark) and every placement (bright), ankle points
            pts = [FOOT0[sd]] + [s["p1"] for s in c.tl[sd]]
            for k, (x, y, yw) in enumerate(pts):
                m = box("FP_%s%d" % (sd, k), (x, y, 0.001), (0.035, 0.035, 0.002), tuple(v * (0.55 if k == 0 else 1.0) for v in col[:3]) + (1,), yw)
                marks.append(m)
        ev = sorted(set([0, c.N] + [e["lift"] for e in c.events] + [e["plant"] for e in c.events]))
        frames = sorted(set(ev + [int(round(c.N * k / 4)) for k in range(1, 4)]))
        paths, labels = [], []
        for v in ("front", "threeq", "feet"):
            for f in frames:
                sc.frame_set(f)
                d = DIRS[v].normalized()
                ctr = Vector((C0.x, C0.y, 0.85 if v != "feet" else 0.0))
                cam.data.ortho_scale = 2.0 if v != "feet" else 0.9
                cam.location = ctr + d * 8.0
                cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
                cam.data.clip_start, cam.data.clip_end = (0.1, 30) if v != "feet" else (8.0 - 0.32, 8.2)   # feet row: only geometry below 0.32 m
                sc.render.resolution_x = sc.render.resolution_y = 240
                p = os.path.join(out_dir, "_%s_%s_f%02d.png" % (c.name, v, f)); sc.render.filepath = p
                bpy.ops.render.render(write_still=True); paths.append(p); labels.append("%s f%d" % (v, f))
        sheet = bx_review._tile(paths, 3, len(frames), os.path.join(out_dir, "CanopyScout_%s_sheet.png" % c.name), labels)
        for p in paths: os.remove(p)
        for m in marks: bpy.data.objects.remove(m, do_unlink=True)
        out[c.name] = {"sheet": sheet, "frames": frames}
    return out

if __name__ == "__main__" or True:
    C0 = idle_com()
    ALL = [Clip(a, t) for a in (45, 90, 180) for t in (1, -1)]
    want = [a for a in ARGS if not a.startswith("-") and a.startswith("Turn")]
    REP = {"C0": [round(C0.x, 4), round(C0.y, 4), round(C0.z, 4)], "foot0": {k: [round(v, 4) for v in t] for k, t in FOOT0.items()}}
    MET = {}
    for c in ALL:
        if want and c.name not in want: continue
        act, over = c.build()
        REP[c.name] = {"action": act.name, "frames": c.N, "overreach_m": round(over, 4)}
        if "--metrics" in ARGS: MET[c.name] = metrics(c, act); REP[c.name]["metrics"] = {k: v for k, v in MET[c.name].items() if k not in ("body_yaw_curve_deg", "events")}
    if "--metrics" in ARGS:
        out = _opt("--metrics"); os.makedirs(os.path.dirname(out), exist_ok=True); json.dump(MET, open(out, "w"), indent=1, default=str)
    arm.animation_data.action = bpy.data.actions.get("CanopyScout_Idle")
    for t in ("csa_solver.py", "csa_author.py", "csa_rope.py", "csa_batches.py", "csa_turn.py"):
        p = os.path.join("/Users/lewis/Documents/GameJam2026/SourceArt/References/CanopyScoutAnim/build", t)
        tx = bpy.data.texts.get(t) or bpy.data.texts.new(t); tx.clear(); tx.write(open(p).read())
    if "--nosave" not in ARGS: bpy.ops.wm.save_mainfile()
    if "--review" in ARGS:   # after the save: the review scene objects are never written to the .blend
        REP["review"] = review([c for c in ALL if not want or c.name in want], _opt("--review"))
    print("RESULT " + json.dumps(REP, default=str))
