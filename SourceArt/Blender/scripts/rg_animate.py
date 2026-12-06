# CHR-GOLEM-001 animation generator. Run inside CHR_RockGolem.blend (Blender 5.3).
# Bakes one 30 fps timeline on the rigid hierarchy (every frame keyed, linear):
#   Startup 1-130 | Idle 140-230 (loop) | Walk 240-300 (loop, in place, 2.17 m/s) | Attack 310-380 (impact frame 344)
# Unity splits the take into clips by these frame ranges (JungleTempleAsset.cs).
import bpy, math, random
from mathutils import Matrix, Vector, Euler, Quaternion

CLIPS = {"Startup": (1, 130), "Idle": (140, 230), "Walk": (240, 300), "Attack": (310, 380)}
FPS = 30
PARTS = ['Pelvis', 'Torso', 'Head', 'UpperArm_L', 'UpperArm_R', 'Forearm_L', 'Forearm_R',
         'Thigh_L', 'Thigh_R', 'Shin_L', 'Shin_R']
O = {n: bpy.data.objects[n] for n in PARTS}
ROOT = bpy.data.objects['SM_RockGolem']

# ---- rest pose (stored once so re-runs are idempotent) ----
if "rg_rest" not in ROOT:
    ROOT["rg_rest"] = {n: [list(O[n].location), list(O[n].rotation_euler)] for n in PARTS}
REST_LOC = {n: Vector(ROOT["rg_rest"][n][0]) for n in PARTS}
REST_ROT = {n: Euler(ROOT["rg_rest"][n][1]) for n in PARTS}
def rest_local(n):
    return Matrix.Translation(REST_LOC[n]) @ REST_ROT[n].to_matrix().to_4x4()

L1, L2 = 1.6, 2.7           # thigh pivot->knee pivot, knee pivot->sole (sagittal)
HIP_Z = 4.3                 # rest hip (thigh pivot) height

def smooth(u): u = max(0.0, min(1.0, u)); return u * u * (3 - 2 * u)
def lerp(a, b, u): return a + (b - a) * u
R = math.radians

def leg_ik(hip_y, hip_z, foot_y, foot_z, pelvis_pitch):
    """Sagittal 2-bone IK, knee bends forward (-Y). Returns local X rotations (thigh, shin)."""
    dy, dz = foot_y - hip_y, foot_z - hip_z
    d = min(math.hypot(dy, dz), L1 + L2 - 1e-4)
    line = math.atan2(dy, -dz)
    a = math.acos(max(-1, min(1, (L1 * L1 + d * d - L2 * L2) / (2 * L1 * d))))
    th = line - a
    ky, kz = hip_y + L1 * math.sin(th), hip_z - L1 * math.cos(th)
    sh = math.atan2(foot_y - ky, -(foot_z - kz))
    return th - pelvis_pitch, sh - th

def pose_local(p):
    """p: dict of offsets -> {name: local Matrix}. Keys: pelvis_z, pelvis_y, pelvis_rot(Euler tuple),
    rot[name] Euler tuple deltas, feet {'L':(y,z),'R':(y,z)} for IK."""
    out = {}
    for n in PARTS:
        loc = REST_LOC[n].copy()
        rot = Euler(REST_ROT[n])
        d = p.get('rot', {}).get(n)
        if d: rot = Euler((rot.x + d[0], rot.y + d[1], rot.z + d[2]))
        if n == 'Pelvis':
            loc.z += p.get('pelvis_z', 0.0); loc.y += p.get('pelvis_y', 0.0)
        out[n] = [loc, rot]
    feet = p.get('feet')
    if feet is not None:
        pr = out['Pelvis'][1]; pz = out['Pelvis'][0].z; py = out['Pelvis'][0].y
        for side, sx in (('L', 1.2), ('R', -1.2)):
            hip_z = pz - 0.1 + sx * math.sin(pr.y) * -1.0   # roll about Y raises one hip
            hip_y = py - 0.1 * math.sin(pr.x)
            fy, fz = feet[side]
            th, sh = leg_ik(hip_y, hip_z, fy, fz, pr.x)
            out['Thigh_' + side][1].x = th
            out['Shin_' + side][1].x = sh
    return {n: Matrix.Translation(v[0]) @ v[1].to_matrix().to_4x4() for n, v in out.items()}

# ---------------- clips ----------------
def idle(f):
    t = 2 * math.pi * (f - CLIPS['Idle'][0]) / (CLIPS['Idle'][1] - CLIPS['Idle'][0])
    br = 0.5 - 0.5 * math.cos(t)                      # breath 0..1
    return pose_local({
        'pelvis_z': -0.10 * br,
        'rot': {'Torso': (-R(2.0) * br, 0, R(1.5) * math.sin(t)),
                'Head': (R(3) * math.sin(t), 0, R(7) * math.sin(t) + R(2) * math.sin(2 * t)),
                'UpperArm_L': (R(2.5) * math.sin(t), -R(2.0) * br, 0),
                'UpperArm_R': (R(2.5) * math.sin(t + 0.6), R(2.0) * br, 0),
                'Forearm_L': (-R(4) * br, 0, 0), 'Forearm_R': (-R(4) * br, 0, 0)},
        'feet': {'L': (0.0, 0.0), 'R': (0.0, 0.0)}})

STRIDE, LIFT, STANCE = 2.6, 0.9, 0.6
def foot_path(ph):
    ph %= 1.0
    if ph < STANCE:                                     # planted, slides back (+Y) at body speed
        return (-STRIDE / 2 + STRIDE * ph / STANCE, 0.0)
    u = (ph - STANCE) / (1 - STANCE)
    return (STRIDE / 2 - STRIDE * smooth(u), LIFT * math.sin(math.pi * u))

def walk(f):
    ph = (f - CLIPS['Walk'][0]) / (CLIPS['Walk'][1] - CLIPS['Walk'][0])
    t = 2 * math.pi * ph
    swingL = math.sin(t + math.pi * 0.0)
    return pose_local({
        'pelvis_z': -0.48 + 0.10 * math.cos(2 * t - 2 * math.pi * 0.3 * 2),
        'pelvis_rot': None,
        'rot': {'Pelvis': (0, R(3.0) * math.sin(t - 0.9), R(5) * math.sin(t)),
                'Torso': (R(5), -R(2.0) * math.sin(t - 0.9), -R(9) * math.sin(t)),
                'Head': (-R(4), 0, R(4) * math.sin(t)),
                'UpperArm_L': (-R(16) * math.sin(t + math.pi), 0, 0),
                'UpperArm_R': (-R(16) * math.sin(t), 0, 0),
                'Forearm_L': (-R(12) - R(8) * max(0, -math.sin(t)), 0, 0),
                'Forearm_R': (-R(12) - R(8) * max(0, math.sin(t)), 0, 0)},
        'feet': {'L': foot_path(ph), 'R': foot_path(ph + 0.5)}})

# attack key poses (frame offset, pose) interpolated with eases
A_REST = {'pelvis_z': 0, 'rot': {}, 'feet': {'L': (0, 0), 'R': (0, 0)}}
A_WIND = {'pelvis_z': -0.4, 'rot': {'Torso': (-R(16), 0, 0), 'Head': (-R(14), 0, 0),
          'UpperArm_L': (-R(165), 0, 0), 'UpperArm_R': (-R(165), 0, 0),
          'Forearm_L': (-R(35), 0, 0), 'Forearm_R': (-R(35), 0, 0)}, 'feet': {'L': (0, 0), 'R': (0, 0)}}
A_HIT = {'pelvis_z': -1.5, 'rot': {'Torso': (R(40), 0, 0), 'Head': (-R(12), 0, 0),
         'UpperArm_L': (-R(55), 0, 0), 'UpperArm_R': (-R(55), 0, 0),
         'Forearm_L': (-R(8), 0, 0), 'Forearm_R': (-R(8), 0, 0)}, 'feet': {'L': (0, 0), 'R': (0, 0)}}
A_HOLD = {'pelvis_z': -1.42, 'rot': {'Torso': (R(37), 0, 0), 'Head': (-R(16), 0, 0),
          'UpperArm_L': (-R(57), 0, 0), 'UpperArm_R': (-R(57), 0, 0),
          'Forearm_L': (-R(10), 0, 0), 'Forearm_R': (-R(10), 0, 0)}, 'feet': {'L': (0, 0), 'R': (0, 0)}}
A_KEYS = [(0, A_REST, None), (24, A_WIND, smooth), (34, A_HIT, lambda u: u ** 2.2),
          (46, A_HOLD, smooth), (70, A_REST, smooth)]

def blend_pose(a, b, u):
    out = {'pelvis_z': lerp(a['pelvis_z'], b['pelvis_z'], u), 'rot': {}, 'feet': a['feet']}
    for n in set(a['rot']) | set(b['rot']):
        x = a['rot'].get(n, (0, 0, 0)); y = b['rot'].get(n, (0, 0, 0))
        out['rot'][n] = tuple(lerp(x[i], y[i], u) for i in range(3))
    return out

def attack(f):
    k = f - CLIPS['Attack'][0]
    for (t0, p0, _), (t1, p1, ease) in zip(A_KEYS, A_KEYS[1:]):
        if t0 <= k <= t1:
            return pose_local(blend_pose(p0, p1, ease((k - t0) / (t1 - t0))))
    return pose_local(A_REST)

# startup: world-space flight from a rock pile, bottom-up
WINDOWS = {'Shin_L': (20, 45), 'Shin_R': (24, 49), 'Thigh_L': (34, 58), 'Thigh_R': (37, 61),
           'Pelvis': (46, 70), 'Torso': (56, 82), 'UpperArm_L': (70, 90), 'UpperArm_R': (72, 92),
           'Forearm_L': (80, 99), 'Forearm_R': (82, 101), 'Head': (92, 110)}
PILE_XY = {'Torso': (0.0, 0.6), 'Pelvis': (2.6, -1.2), 'Head': (-1.4, -2.6),
           'UpperArm_L': (3.6, 1.9), 'UpperArm_R': (-3.4, 1.6), 'Forearm_L': (1.4, 3.4),
           'Forearm_R': (-3.7, -1.3), 'Thigh_L': (0.9, -2.9), 'Thigh_R': (-2.0, 3.3),
           'Shin_L': (4.0, -0.2), 'Shin_R': (-1.6, -0.9)}
PILE_ROT = {'Torso': (R(-78), R(12), R(20))}

def world_rest():
    loc = {n: rest_local(n) for n in PARTS}
    W = {}
    def w(n):
        if n in W: return W[n]
        par = O[n].parent
        W[n] = (w(par.name) if par.name in O else ROOT.matrix_world) @ loc[n]
        return W[n]
    for n in PARTS: w(n)
    return W

def build_pile():
    rnd = random.Random(7)
    P = {}
    for n in PARTS:
        # X near +-90 deg lays the part's long (Z) axis flat; Y rolls it, Z spins it on the ground
        e = PILE_ROT.get(n, (rnd.choice((-1, 1)) * rnd.uniform(R(70), R(110)), rnd.uniform(-math.pi, math.pi), rnd.uniform(-math.pi, math.pi)))
        rm = Euler(e).to_matrix()
        zmin = min((rm @ v.co).z for v in O[n].data.vertices)
        x, y = PILE_XY[n]
        P[n] = Matrix.Translation((x, y, -zmin - 0.05)) @ rm.to_4x4()
    return P

def startup_world(f, WR, P):
    W = {}
    for n in PARTS:
        s, e = WINDOWS[n]
        u = (f - s) / (e - s)
        pl, pr, _ = P[n].decompose(); rl, rr, _ = WR[n].decompose()
        if u <= 0:
            loc, q = pl.copy(), pr.copy()
            if f > 12:   # rumble before lift-off
                amp = 0.06 * min(1, (f - 12) / 8.0)
                loc += Vector((amp * math.sin(f * 2.3 + s), amp * math.sin(f * 3.1 + s * 2), abs(amp * math.sin(f * 2.7 + s))))
        else:
            e2 = smooth(u)
            loc = pl.lerp(rl, e2) + Vector((0, 0, 1.6 * math.sin(math.pi * min(u, 1))))
            q = pr.slerp(rr, e2)
        W[n] = Matrix.Translation(loc) @ q.to_matrix().to_4x4()
    return W

def settle(f):  # 110-130 after assembly: crouch, roar, arms out
    u = (f - 110) / 20.0
    b = math.sin(math.pi * smooth(u))
    dip = math.sin(math.pi * min(1, u * 2.5)) * (1 if u < 0.4 else 0)
    return pose_local({'pelvis_z': -0.35 * dip,
                       'rot': {'Torso': (-R(9) * b, 0, 0), 'Head': (-R(18) * b, 0, 0),
                               'UpperArm_L': (0, -R(11) * b, 0), 'UpperArm_R': (0, R(11) * b, 0),
                               'Forearm_L': (-R(20) * b, 0, 0), 'Forearm_R': (-R(20) * b, 0, 0)},
                       'feet': {'L': (0, 0), 'R': (0, 0)}})

def locals_from_world(W):
    out = {}
    for n in PARTS:
        par = O[n].parent
        pw = W[par.name] if par.name in O else ROOT.matrix_world
        out[n] = pw.inverted() @ W[n]
    return out

def local_at(f, WR, P):
    if f <= CLIPS['Startup'][1]:
        if f < 110: return locals_from_world(startup_world(f, WR, P))
        return settle(f)
    if CLIPS['Idle'][0] <= f <= CLIPS['Idle'][1]: return idle(f)
    if CLIPS['Walk'][0] <= f <= CLIPS['Walk'][1]: return walk(f)
    if CLIPS['Attack'][0] <= f <= CLIPS['Attack'][1]: return attack(f)
    return {n: rest_local(n) for n in PARTS}

def run():
    sc = bpy.context.scene
    sc.render.fps = FPS; sc.render.fps_base = 1
    sc.frame_start, sc.frame_end = 1, CLIPS['Attack'][1]
    WR, P = world_rest(), build_pile()
    for n in PARTS:
        o = O[n]; o.animation_data_clear(); o.rotation_mode = 'XYZ'
    def key(f, prev):
        L = local_at(f, WR, P)
        for n in PARTS:
            loc, q, _ = L[n].decompose()
            e = q.to_euler('XYZ', prev[n]); prev[n] = e
            O[n].location = loc; O[n].rotation_euler = e
            O[n].keyframe_insert('location', frame=f)
            O[n].keyframe_insert('rotation_euler', frame=f)
    # Euler continuity anchored on the rest pose: startup baked backwards from assembly (frame 110),
    # everything after baked forwards, so no clip starts on a flipped equivalent rotation
    prev = {n: Euler(REST_ROT[n]) for n in PARTS}
    for f in range(110, 0, -1): key(f, prev)
    prev = {n: Euler(REST_ROT[n]) for n in PARTS}
    for f in range(110, CLIPS['Attack'][1] + 1): key(f, prev)
    for n in PARTS:
        act = O[n].animation_data.action
        act.name = 'RG_' + n
        from bpy_extras.anim_utils import action_get_channelbag_for_slot
        cb = action_get_channelbag_for_slot(act, O[n].animation_data.action_slot)
        for fc in cb.fcurves:
            for k in fc.keyframe_points: k.interpolation = 'LINEAR'
    sc.frame_set(1)
    return {'frames': sc.frame_end, 'parts': len(PARTS)}

if __name__ == "__main__" or True:
    print(run())
