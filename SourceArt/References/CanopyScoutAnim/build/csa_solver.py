# JAM-019 Canopy Scout animation solver (CC4 'Female' rig, 142 bones). Original procedural keyframes,
# ported from the JAM-006/008 Adventurer solver. Blender armature space: forward = -Y, up = +Z, character's left = +X.
import bpy, math
from mathutils import Vector, Quaternion, Matrix

FPS = 30
R = math.radians
arm = bpy.data.objects["Female"]
B = arm.data.bones
RR = {b.name: b.matrix_local.to_quaternion() for b in B}
HEAD = {b.name: b.head_local.copy() for b in B}
TAIL = {b.name: b.tail_local.copy() for b in B}
PARENT = {b.name: (b.parent.name if b.parent else None) for b in B}
def _depth(n):
    d = 0
    while PARENT[n]: n = PARENT[n]; d += 1
    return d
ORDER = sorted(PARENT, key=_depth)

HIP = "CC_Base_Hip"
def S(side, part): return "CC_Base_%s_%s" % ("L" if side == "Left" else "R", part)
SIDES = (("Left", 1), ("Right", -1))

def qx(a): return Quaternion((1, 0, 0), a)
def qy(a): return Quaternion((0, 1, 0), a)
def qz(a): return Quaternion((0, 0, 1), a)
def qa(axis, a): return Quaternion(Vector(axis).normalized(), a)
def rdir(n): return (TAIL[n] - HEAD[n]).normalized()
def lerp(a, b, t): return a + (b - a) * t
def smooth(t): t = max(0.0, min(1.0, t)); return t * t * (3 - 2 * t)
def slerp(a, b, t):
    if a.dot(b) < 0: b = -b
    return a.slerp(b, t)

L1 = (HEAD[S("Left", "Calf")] - HEAD[S("Left", "Thigh")]).length
L2 = (HEAD[S("Left", "Foot")] - HEAD[S("Left", "Calf")]).length
LA1 = (HEAD[S("Left", "Forearm")] - HEAD[S("Left", "Upperarm")]).length
LA2 = (HEAD[S("Left", "Hand")] - HEAD[S("Left", "Forearm")]).length
ANK_H = HEAD[S("Left", "Foot")].z            # 0.054: rest ankle height; rest sole sits at -0.002 (kept)
SOLE_Z = -0.002
HEEL = Vector((0, 0.065, -(ANK_H - SOLE_Z)))  # heel contact relative to the ankle (measured on the boot mesh)
BALL = Vector((0, -0.180, -(ANK_H - SOLE_Z))) # boot front pivot: the boot is weighted rigidly to the Foot bone, so it rolls on the sole front

# hand frames (rest world): long axis, palm normal and the curl axis (positive = toward the palm)
HAND = {}
for side, sgn in SIDES:
    h = (HEAD[S(side, "Mid1")] - HEAD[S(side, "Hand")]).normalized()
    ac = (HEAD[S(side, "Index1")] - HEAD[S(side, "Pinky1")]).normalized()
    n = h.cross(ac).normalized()
    if (HEAD[S(side, "Thumb2")] - HEAD[S(side, "Hand")]).dot(n) < 0: n = -n
    curl = ac if ac.cross(h).dot(n) > 0 else -ac
    HAND[side] = dict(h=h, n=n, curl=curl)

def leg_frame(d, n):
    c2 = n.cross(d).normalized(); c3 = d.cross(c2)
    return Matrix((d, c2, c3)).transposed()

def rest_chain_frames(a, b, c, pole0):
    u0 = (HEAD[c] - HEAD[a]).normalized()
    w0 = (pole0 - pole0.dot(u0) * u0).normalized()
    n0 = u0.cross(w0).normalized()
    return leg_frame((HEAD[b] - HEAD[a]).normalized(), n0), leg_frame((HEAD[c] - HEAD[b]).normalized(), n0)
REST_LEG = {s: rest_chain_frames(S(s, "Thigh"), S(s, "Calf"), S(s, "Foot"), Vector((0, -1, 0))) for s, _ in SIDES}
REST_ARM = {s: rest_chain_frames(S(s, "Upperarm"), S(s, "Forearm"), S(s, "Hand"), Vector((0, 1, 0))) for s, _ in SIDES}

def two_bone(H, A, la, lb, pole, F0):
    v = A - H; d = v.length
    dmax = (la + lb) * 0.9995; dmin = abs(la - lb) + 0.05
    over = max(0.0, d - dmax)
    d = max(dmin, min(dmax, d)); u = v.normalized()
    w = (pole - pole.dot(u) * u).normalized()
    ca = (la * la + d * d - lb * lb) / (2 * la * d); ca = max(-1, min(1, ca))
    K = H + la * (ca * u + math.sqrt(1 - ca * ca) * w)
    Aeff = H + u * d
    n = u.cross(w).normalized()
    Du = (leg_frame((K - H).normalized(), n) @ F0[0].transposed()).to_quaternion()
    Dl = (leg_frame((Aeff - K).normalized(), n) @ F0[1].transposed()).to_quaternion()
    return Du, Dl, K, Aeff, over

def ankle_from_contact(x, yref, pitch, zground=0.0):
    """Flat-foot ankle reference (x, yref); pitch>0 = heel up (pivot ball), <0 = toe up (pivot heel)."""
    q = qx(pitch)
    if pitch >= 0:
        piv = Vector((x, yref, ANK_H + zground)) + BALL
        return piv - q @ BALL
    piv = Vector((x, yref, ANK_H + zground)) + HEEL
    return piv - q @ HEEL

FINGERS = ("Index", "Mid", "Ring", "Pinky")
POST_ARMS = None   # JAM-022: optional hook(spec, D, P) run after the arms (rope finger wrap); None = Batch 1 behaviour
FINGER_BIAS = {"Index": 0.8, "Mid": 1.0, "Ring": 1.1, "Pinky": 1.2}

def solve(spec):
    D, P = {}, {}
    hz = spec.get("hips_rot", (0, 0, 0))  # yaw, lean(+fwd, about X), roll
    D[HIP] = spec["hips_q"] if spec.get("hips_q") is not None else qz(hz[0]) @ qx(hz[1]) @ qy(hz[2])
    hoff = Vector(spec.get("hips_off", (0, 0, 0)))
    P[HIP] = HEAD[HIP] + hoff
    def fk(n, q_local, par=None):
        par = par or PARENT[n]
        D[n] = D[par] @ q_local
        P[n] = P[par] + D[par] @ (HEAD[n] - HEAD[par])
    sp = spec.get("spine", (0, 0, 0)); ch = spec.get("chest", (0, 0, 0))
    qs = Quaternion().slerp(qz(sp[0]) @ qx(sp[1]) @ qy(sp[2]), 0.5)
    fk("CC_Base_Waist", qs); fk("CC_Base_Spine01", qs)
    fk("CC_Base_Spine02", qz(ch[0]) @ qx(ch[1]) @ qy(ch[2]))
    ht = spec.get("head", (0, 0, 0)); hq = qz(ht[0]) @ qx(ht[1]) @ qy(ht[2])
    Dt = slerp(hq, D["CC_Base_Spine02"] @ hq, spec.get("head_rel", 0.0))   # 0 = stabilised in world, 1 = follows chest
    corr = D["CC_Base_Spine02"].inverted() @ Dt
    fk("CC_Base_NeckTwist01", Quaternion().slerp(corr, 0.3))
    fk("CC_Base_NeckTwist02", Quaternion().slerp(corr, 0.3))
    fk("CC_Base_Head", D["CC_Base_NeckTwist02"].inverted() @ Dt)
    over = {}
    for side, sgn in SIDES:
        a = spec["arms"][side]
        sh, up, lo, hd = S(side, "Clavicle"), S(side, "Upperarm"), S(side, "Forearm"), S(side, "Hand")
        fk(sh, qy(-sgn * a.get("shrug", 0.0)) @ qz(-sgn * a.get("sfwd", 0.0)))
        Dc = D[sh]
        P[up] = P[sh] + Dc @ (HEAD[up] - HEAD[sh])
        tgt = Dc @ (qy(-sgn * a["abd"]) @ qx(-a["swing"]) @ Vector((0, 0, -1)))
        Dfu = (Dc @ rdir(up)).rotation_difference(tgt) @ Dc
        Dfu = qa(tgt, sgn * a.get("twist", 0.0)) @ Dfu          # + = palm turns forward (outward rotation)
        u = tgt.normalized()
        f = D["CC_Base_Spine02"] @ Vector((0, -1, 0)); fp = (f - f.dot(u) * u)
        fp = fp.normalized() if fp.length > 1e-4 else (D["CC_Base_Spine02"] @ Vector((0, 0, 1)))
        e = a["elbow"]
        lt = math.cos(e) * u + math.sin(e) * fp
        Dfl = (Dfu @ rdir(lo)).rotation_difference(lt) @ Dfu
        Dfl = qa(lt, sgn * a.get("pron", 0.0)) @ Dfl
        w = a.get("ikw", 0.0)
        if w > 1e-6 and a.get("ik") is not None:
            pole = Vector(a.get("pole") or (sgn * 0.8, 0.6, -0.2)).normalized()
            Diu, Dil, _, _, ov = two_bone(P[up], Vector(a["ik"]), LA1, LA2, pole, REST_ARM[side])
            over[side + "Arm"] = ov * w
            D[up] = slerp(Dfu, Diu, w); D[lo] = slerp(Dfl, Dil, w)
        else:
            D[up], D[lo] = Dfu, Dfl
        P[lo] = P[up] + D[up] @ (HEAD[lo] - HEAD[up])
        hf = HAND[side]
        fk(hd, qa(hf["curl"], a.get("wrist", 0.0)) @ qa(hf["h"], a.get("wrist_roll", 0.0)), par=lo)
        if a.get("hand_D") is not None and a.get("hand_w", 1.0) > 1e-6:   # JAM-022: world-space hand orientation (rope grip)
            D[hd] = slerp(D[hd], Quaternion(a["hand_D"]), a.get("hand_w", 1.0))
        c = a.get("curl", 0.35)
        for fn in FINGERS:
            k = c * FINGER_BIAS[fn]
            for i, amt in ((1, R(18)), (2, R(30)), (3, R(18))):
                fk(S(side, "%s%d" % (fn, i)), qa(hf["curl"], k * amt * 2.0))
        tc = a.get("thumb", 0.3)
        tw = a.get("thumb_wrap", 0.0)   # JAM-022: thumb opposes the fingers around a rope (0 = Batch 1 behaviour)
        for i in (1, 2, 3):
            fk(S(side, "Thumb%d" % i), qa(hf["h"], 0.0) @ qa(hf["curl"], tc * R(12)) @ qa(hf["n"], -sgn * tw * (R(25) if i == 1 else R(35))))
    if POST_ARMS is not None: POST_ARMS(spec, D, P)
    for side, sgn in SIDES:
        lg = spec["legs"][side]
        up, lo, ft, to = S(side, "Thigh"), S(side, "Calf"), S(side, "Foot"), S(side, "ToeBase")
        H = P[HIP] + D[HIP] @ (HEAD[up] - HEAD[HIP])
        rw = lg.get("relw", 0.0)
        A = Vector(lg["ankle"])
        pole = Vector((sgn * lg.get("knee_out", 0.12), -1, lg.get("pole_z", 0.0))).normalized()
        Dfoot = qz(lg.get("yaw", 0.0)) @ qx(lg["pitch"])
        if rw > 1e-6 and lg.get("ankle_rel") is not None:
            A = A.lerp(P[HIP] + D[HIP] @ Vector(lg["ankle_rel"]), rw)
            pole = pole.lerp(D[HIP] @ pole, rw).normalized()
            Dfoot = slerp(Dfoot, D[HIP] @ qx(lg["pitch"]), rw)
        Du, Dl, K, Aeff, ov = two_bone(H, A, L1, L2, pole, REST_LEG[side])
        fr = lg.get("foot_rel")   # JAM-028: (flex about the knee hinge, + = toes down; twist about the shin) relative to the shin; None = world foot (old behaviour)
        frw = lg.get("foot_rel_w", 1.0 if fr is not None else 0.0)
        if fr is not None and frw > 1e-6:
            sd = (Aeff - K).normalized(); hn = (K - H).cross(Aeff - K)
            hn = hn.normalized() if hn.length > 1e-6 else (Dl @ Vector((1, 0, 0)))
            Dfoot = slerp(Dfoot, qa(sd, fr[1]) @ qa(hn, fr[0]) @ Dl, min(1.0, frw))
        D[up], D[lo] = Du, Dl; P[up] = H; P[lo] = K
        D[ft] = Dfoot; P[ft] = Aeff
        flat = qz(lg.get("yaw", 0.0))
        D[to] = flat if (lg["pitch"] > 0 and lg.get("toe_flat", True) and rw < 0.5) else D[ft] @ qx(lg.get("toe_rel", 0.0))
        P[to] = Aeff + D[ft] @ (HEAD[to] - HEAD[ft])
        D[S(side, "ToeBaseShareBone")] = slerp(D[ft], D[to], 0.5)
        over[side + "Leg"] = ov
    spec["_over"] = over
    out = {}
    for n in ORDER:
        par = PARENT[n]
        if n not in D:
            D[n] = D[par] if par else Quaternion()
        Q = D[n] if par is None else D[par].inverted() @ D[n]
        basis = RR[n].inverted() @ Q @ RR[n]
        loc = RR[n].inverted() @ hoff if n == HIP else None
        out[n] = (basis.normalized(), loc)
    return out, D, P

# centre of mass from segment fractions (Dempster/Winter), used for humanoid root-motion paths
SEG = []
def _seg(a, b, m, t=0.5): SEG.append((a, b, m, t))
_seg(HIP, "CC_Base_Waist", 0.142); _seg("CC_Base_Waist", "CC_Base_Spine02", 0.139); _seg("CC_Base_Spine02", "CC_Base_NeckTwist01", 0.216)
_seg("CC_Base_Head", None, 0.081)
for _s, _ in SIDES:
    _seg(S(_s, "Upperarm"), S(_s, "Forearm"), 0.028, 0.436); _seg(S(_s, "Forearm"), S(_s, "Hand"), 0.016, 0.43); _seg(S(_s, "Hand"), None, 0.006)
    _seg(S(_s, "Thigh"), S(_s, "Calf"), 0.100, 0.433); _seg(S(_s, "Calf"), S(_s, "Foot"), 0.0465, 0.433); _seg(S(_s, "Foot"), None, 0.0145)

def com_from_pose():
    """COM from the evaluated pose bones (armature space)."""
    pbs = arm.pose.bones; tot = Vector(); m = 0.0
    for a, b, w, t in SEG:
        pa = pbs[a].head
        if b is None:
            p = pa + (pbs[a].tail - pa) * 0.5
        else:
            p = pa.lerp(pbs[b].head, t)
        tot += p * w; m += w
    return tot / m

def apply_pose(pose):
    prev = {}
    for bn, (q, loc) in pose.items():
        pb = arm.pose.bones[bn]; pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = q
        pb.location = loc if loc is not None else (0, 0, 0)
