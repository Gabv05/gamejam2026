# CHR-MONKEY-001 animation generator. Run inside CHR_MonkeyEnemy.blend (Blender 5.3), headless:
#   Blender -b SourceArt/Blender/CHR_MonkeyEnemy.blend --factory-startup --python-exit-code 1 -P SourceArt/Blender/scripts/me_animate.py -- [--save] [--export]
# Bakes one 30 fps timeline on the existing 19-bone rig (every frame keyed, linear, quaternions):
#   Idle 1-61 (loop, 2 s) | Run 70-88 (loop, 0.6 s, in place, 2.0 m/s) | Attack 100-130 (two-fist slam, impact frame 119)
# Unity splits the take into clips by these frame ranges (Assets/_Game/Scripts/Editor/JungleTempleAsset.cs, MonkeyClips).
# Poses are rotations in the rig's rest (armature) axes, applied down the chain: +X pitches forward (nose down; a hanging
# limb swings back), +Z turns to the monkey's own left, Y rolls. The character faces -Y. Legs use 2-bone sagittal IK to foot targets.
import bpy, math, sys
from mathutils import Matrix, Vector, Quaternion

FPS = 30
CLIPS = {"Idle": (1, 61), "Run": (70, 88), "Attack": (100, 130)}
RUN_SPEED = 2.0                     # m/s; gameplay should move the monkey at this speed (or scale Animator speed to match)
IMPACT_FRAME = 119                  # Attack hit frame (t = 0.633 s into the clip)
ARM = bpy.data.objects["SM_MonkeyEnemy"]
BONES = [b.name for b in ARM.data.bones]
REST = {b.name: b.matrix_local.copy() for b in ARM.data.bones}
HEAD = {b.name: b.head_local.copy() for b in ARM.data.bones}
TAIL = {b.name: b.tail_local.copy() for b in ARM.data.bones}
R = math.radians
TAU = 2 * math.pi


def rx(a): return Matrix.Rotation(a, 4, "X")
def ry(a): return Matrix.Rotation(a, 4, "Y")
def rz(a): return Matrix.Rotation(a, 4, "Z")
def smooth(u): u = max(0.0, min(1.0, u)); return u * u * (3 - 2 * u)
def lerp(a, b, u): return a + (b - a) * u
def ang(y, z): return math.atan2(z, y)


def delta(name, pitch=0.0, yaw=0.0, roll=0.0, loc=(0.0, 0.0, 0.0)):
    """Rest-space delta about the bone head: T(h+loc) Rz Ry Rx T(-h)."""
    h = HEAD[name]
    return Matrix.Translation(h + Vector(loc)) @ rz(yaw) @ ry(roll) @ rx(pitch) @ Matrix.Translation(-h)


def leg_ik(side, hips_m, foot_y, foot_z):
    """2-bone IK in the hips' rest frame (YZ plane), knee forward (-Y). Returns (thigh, shin) pitch deltas."""
    th, sh = "Thigh." + side, "Shin." + side
    H, K0, A0 = HEAD[th], HEAD[sh], TAIL[sh]
    T = hips_m.inverted() @ Vector((A0.x, foot_y, foot_z))
    hy, hz = H.y, H.z
    L1 = math.hypot(K0.y - hy, K0.z - hz)
    L2 = math.hypot(A0.y - K0.y, A0.z - K0.z)
    dy, dz = T.y - hy, T.z - hz
    d = max(abs(L1 - L2) + 1e-4, min(math.hypot(dy, dz), L1 + L2 - 1e-4))
    u = ang(dy, dz)
    a = math.acos(max(-1.0, min(1.0, (L1 * L1 + d * d - L2 * L2) / (2 * L1 * d))))
    cands = [(hy + L1 * math.cos(u + s * a), hz + L1 * math.sin(u + s * a)) for s in (1, -1)]
    ky, kz = min(cands, key=lambda k: k[0])                               # knee forward
    ty, tz = hy + d * math.cos(u), hz + d * math.sin(u)
    a1 = ang(ky - hy, kz - hz) - ang(K0.y - hy, K0.z - hz)
    a2 = ang(ty - ky, tz - kz) - (ang(A0.y - K0.y, A0.z - K0.z) + a1)
    return a1, a2


# ---------------------------------------------------------------- pose description
# A pose is a dict of parameters; legs come from foot targets (armature space, ankle height).
REST_FOOT_Y, ANKLE_Z = HEAD["Foot.L"].y, HEAD["Foot.L"].z


def base_pose():
    return {"hips_loc": [0.0, 0.0, 0.0], "hips": [0.0, 0.0, 0.0], "spine": [0.0, 0.0, 0.0], "chest": [0.0, 0.0, 0.0],
            "neck": [0.0, 0.0, 0.0], "head": [0.0, 0.0, 0.0],
            "shoulder": {"L": [0.0, 0.0, 0.0], "R": [0.0, 0.0, 0.0]}, "upper": {"L": [0.0, 0.0, 0.0], "R": [0.0, 0.0, 0.0]},
            "fore": {"L": [0.0, 0.0, 0.0], "R": [0.0, 0.0, 0.0]}, "hand": {"L": [0.0, 0.0, 0.0], "R": [0.0, 0.0, 0.0]},
            "foot": {"L": [REST_FOOT_Y, ANKLE_Z, 0.0], "R": [REST_FOOT_Y, ANKLE_Z, 0.0]}}   # y, z, extra pitch


def mix(a, b, u):
    if isinstance(a, dict): return {k: mix(a[k], b[k], u) for k in a}
    return [lerp(x, y, u) for x, y in zip(a, b)]


def idle_pose(f):
    p = base_pose(); ph = (f - 1) / 60.0 * TAU            # one loop = 60 frames; breathing twice per loop
    br = math.sin(2 * ph)
    p["hips_loc"] = [0.01 * math.sin(ph), 0.01, -0.045 + 0.006 * br]
    p["hips"] = [0.16, 0.03 * math.sin(ph + 0.4), 0.035 * math.sin(ph)]
    p["spine"] = [0.10 + 0.02 * br, -0.02 * math.sin(ph + 0.4), 0.0]
    p["chest"] = [0.08 + 0.035 * math.sin(2 * ph - 0.5), 0.0, -0.02 * math.sin(ph)]
    p["neck"] = [-0.24 - 0.03 * math.sin(2 * ph - 0.9), 0.0, 0.0]
    p["head"] = [-0.08 + 0.04 * math.sin(2 * ph + 1.2), 0.42 * math.sin(ph) + 0.12 * math.sin(2 * ph), 0.06 * math.sin(ph + 0.6)]
    for s, m in (("L", 1), ("R", -1)):
        lag = 0.0 if s == "L" else 0.5
        p["shoulder"][s] = [0.0, 0.0, -m * (0.05 + 0.04 * math.sin(2 * ph - 0.4))]
        p["upper"][s] = [-0.14 - 0.06 * math.sin(ph + 0.8 + lag), 0.0, -m * 0.08]
        p["fore"][s] = [-0.32 - 0.07 * math.sin(ph + 1.3 + lag), 0.0, 0.0]
        p["hand"][s] = [-0.15 - 0.08 * math.sin(ph + 1.8 + lag), 0.0, m * 0.1]
    return p


def run_pose(f):
    p = base_pose(); T = 18.0; u = ((f - 70) / T) % 1.0; ph = u * TAU
    cycle = RUN_SPEED * T / FPS                           # 1.2 m per cycle
    duty, cy = 0.32, REST_FOOT_Y - 0.02
    half = 0.5 * duty * cycle
    def foot(uu):
        uu %= 1.0
        if uu < duty:                                     # planted: slides back at exactly the run speed (in place)
            return [cy - half + uu * cycle, ANKLE_Z, 0.0]
        s = (uu - duty) / (1 - duty)                       # swing: heel kicks up behind, then reaches forward
        y = (cy + half) + ((cy - half - 0.03) - (cy + half)) * smooth(s * 1.08) + 0.03 * smooth((s - 0.9) / 0.1)
        z = ANKLE_Z + 0.17 * math.sin(math.pi * s) ** 0.8 + 0.05 * math.sin(math.pi * min(1.0, s * 1.6)) * (1 - s)
        toe = 0.55 * math.sin(math.pi * min(1.0, s * 1.4)) - 0.15 * smooth((s - 0.8) / 0.2)
        return [y, z, toe]
    p["foot"]["L"] = foot(u); p["foot"]["R"] = foot(u + 0.5)
    bob = math.cos(2 * (ph - TAU * (0.16 + 0.12)))       # lowest just after mid-stance, highest in flight
    p["hips_loc"] = [0.012 * math.sin(ph), 0.0, -0.075 + 0.022 * bob]
    p["hips"] = [0.34, 0.14 * math.sin(ph), 0.05 * math.cos(ph)]
    p["spine"] = [0.10 + 0.02 * bob, -0.08 * math.sin(ph), 0.0]
    p["chest"] = [0.10 + 0.03 * math.sin(2 * ph + 0.6), -0.12 * math.sin(ph - 0.3), -0.03 * math.cos(ph)]
    p["neck"] = [-0.36 - 0.04 * bob, 0.05 * math.sin(ph - 0.6), 0.0]
    p["head"] = [-0.22 - 0.04 * math.sin(2 * ph - 0.8), 0.05 * math.sin(ph - 0.9), 0.0]
    for s, m in (("L", 1), ("R", -1)):
        sw = math.cos(ph - 0.35) * m                       # arm opposite to its leg, 0.35 rad behind (overlap)
        p["shoulder"][s] = [0.12 * sw, 0.0, -m * 0.06]
        p["upper"][s] = [-0.15 + 0.55 * sw, 0.0, -m * 0.10]
        p["fore"][s] = [-0.85 - 0.25 * max(0.0, -sw) - 0.12 * math.sin(ph - 0.9) * m, 0.0, 0.0]
        p["hand"][s] = [-0.25 + 0.2 * math.cos(ph - 1.0) * m, 0.0, m * 0.08]
    return p


def attack_pose(f):
    ready = idle_pose(1)
    wind = base_pose()
    wind["hips_loc"] = [0.0, 0.05, -0.10]; wind["hips"] = [-0.06, 0.0, 0.0]
    wind["spine"] = [-0.16, 0.0, 0.0]; wind["chest"] = [-0.22, 0.0, 0.0]; wind["neck"] = [0.02, 0.0, 0.0]; wind["head"] = [-0.18, 0.0, 0.0]
    for s, m in (("L", 1), ("R", -1)):
        wind["shoulder"][s] = [-0.15, 0.0, -m * 0.22]; wind["upper"][s] = [-2.55, 0.0, -m * 0.12]
        wind["fore"][s] = [-0.85, 0.0, 0.0]; wind["hand"][s] = [-0.3, 0.0, 0.0]
    peak = mix(wind, wind, 0)                               # micro-anticipation: push further for the last frames
    peak["hips_loc"][2] = -0.12; peak["chest"][0] = -0.30; peak["spine"][0] = -0.2
    for s in "LR": peak["upper"][s][0] = -2.75; peak["fore"][s][0] = -1.0
    hit = base_pose()
    hit["hips_loc"] = [0.0, -0.06, -0.14]; hit["hips"] = [0.42, 0.0, 0.0]
    hit["spine"] = [0.28, 0.0, 0.0]; hit["chest"] = [0.26, 0.0, 0.0]; hit["neck"] = [-0.55, 0.0, 0.0]; hit["head"] = [-0.22, 0.0, 0.0]
    for s, m in (("L", 1), ("R", -1)):
        hit["shoulder"][s] = [0.18, 0.0, m * 0.05]; hit["upper"][s] = [-0.95, 0.0, m * 0.06]
        hit["fore"][s] = [-0.12, 0.0, 0.0]; hit["hand"][s] = [0.25, 0.0, 0.0]
    for s in "LR": hit["upper"][s][0] = solve_arm(hit, s, FIST_Z)       # fists land on the ground in front
    over = mix(hit, hit, 0)                                 # settle: body keeps sinking while the fists stay on the ground
    over["hips_loc"][2] = -0.16; over["chest"][0] = 0.30; over["neck"][0] = -0.6
    for s in "LR": over["upper"][s][0] = solve_arm(over, s, FIST_Z)
    # (frame, pose, ease into this key)
    keys = [(100, ready, None), (111, wind, "inout"), (115, peak, "out"), (IMPACT_FRAME, hit, "in"),
            (121, over, "out"), (124, over, None), (130, ready, "inout")]
    for (f0, a, _), (f1, b, e) in zip(keys, keys[1:]):
        if f0 <= f <= f1:
            u = (f - f0) / (f1 - f0)
            u = {"inout": smooth(u), "in": u * u, "out": 1 - (1 - u) ** 2, None: u}[e]
            return mix(a, b, u)
    return ready


FIST_Z = 0.045                      # hand tail height at the slam (fist resting on the ground)


def chain_point(p, side, bone_point):
    """Armature-space position of TAIL[bone_point] under pose p (hips -> chest -> arm chain)."""
    D = pose_matrices(p, legs=False)
    m = D["Hips"] @ D["Spine"] @ D["Chest"]
    for b in ("Shoulder", "UpperArm", "Forearm", "Hand"):
        m = m @ D[f"{b}.{side}"]
        if b == bone_point: break
    return m @ TAIL[f"{bone_point}.{side}"]


def solve_arm(p, side, z):
    """Upper-arm pitch that puts the hand tip at height z, searching forward of straight down."""
    lo, hi = -3.0, 0.5
    def h(a):
        q = mix(p, p, 0); q["upper"][side][0] = a
        return chain_point(q, side, "Hand").z - z
    best = min((abs(h(a)), a) for a in [lo + i * (hi - lo) / 70 for i in range(71)] if chain_point(dict(p, upper={**p["upper"], side: [a, p["upper"][side][1], p["upper"][side][2]]}), side, "Hand").y < HEAD["Hips"].y - 0.15)[1]
    a, b = best - 0.05, best + 0.05
    for _ in range(40):
        mid = 0.5 * (a + b)
        if (h(a) < 0) == (h(mid) < 0): a = mid
        else: b = mid
    return 0.5 * (a + b)


def pose_matrices(p, legs=True):
    """Rest-space deltas per bone; legs solved with IK under the hips' delta."""
    D = {}
    D["Hips"] = delta("Hips", *p["hips"], loc=p["hips_loc"])
    D["Spine"] = delta("Spine", *p["spine"]); D["Chest"] = delta("Chest", *p["chest"])
    D["Neck"] = delta("Neck", *p["neck"]); D["Head"] = delta("Head", *p["head"])
    for s, m in (("L", 1), ("R", -1)):
        for key, bone in (("shoulder", "Shoulder"), ("upper", "UpperArm"), ("fore", "Forearm"), ("hand", "Hand")):
            pitch, yaw, roll = p[key][s]
            D[f"{bone}.{s}"] = delta(f"{bone}.{s}", pitch, m * yaw, roll)
        if not legs: continue
        fy, fz, extra = p["foot"][s]
        a1, a2 = leg_ik(s, D["Hips"], fy, fz)
        D[f"Thigh.{s}"] = delta(f"Thigh.{s}", a1)
        D[f"Shin.{s}"] = delta(f"Shin.{s}", a2)
        D[f"Foot.{s}"] = delta(f"Foot.{s}", -(p["hips"][0] + a1 + a2) + extra)
    return D


def pose_at(f):
    if CLIPS["Idle"][0] <= f <= CLIPS["Idle"][1]: return idle_pose(f)
    if CLIPS["Run"][0] <= f <= CLIPS["Run"][1]: return run_pose(f)
    if CLIPS["Attack"][0] <= f <= CLIPS["Attack"][1]: return attack_pose(f)
    return idle_pose(1)


def bake():
    sc = bpy.context.scene
    sc.render.fps, sc.render.fps_base = FPS, 1.0
    sc.frame_start, sc.frame_end = 1, CLIPS["Attack"][1]
    ad = ARM.animation_data_create()
    old = ad.action
    act = bpy.data.actions.get("MonkeyEnemy_Anim") or bpy.data.actions.new("MonkeyEnemy_Anim")
    if old and old is not act: ad.action = None
    act.use_fake_user = True
    ad.action = act
    for pb in ARM.pose.bones: pb.rotation_mode = "QUATERNION"
    # clear existing curves on this action (idempotent re-runs)
    from bpy_extras import anim_utils
    slot = ad.action_slot
    if slot is not None:
        cb = anim_utils.action_get_channelbag_for_slot(act, slot)
        if cb is not None:
            for fc in list(cb.fcurves): cb.fcurves.remove(fc)
    prevq = {}
    frames = [f for a, b in CLIPS.values() for f in range(a, b + 1)]
    for f in frames:
        D = pose_matrices(pose_at(f))
        for pb in ARM.pose.bones:
            n = pb.name
            M = D.get(n, Matrix.Identity(4))
            basis = REST[n].inverted() @ M @ REST[n]
            loc, q, _ = basis.decompose()
            if n in prevq and prevq[n].dot(q) < 0: q.negate()
            prevq[n] = q.copy()
            pb.location = loc if n == "Hips" else Vector((0, 0, 0))
            pb.rotation_quaternion = q
            pb.scale = (1, 1, 1)
            pb.keyframe_insert("location", frame=f, group=n)
            pb.keyframe_insert("rotation_quaternion", frame=f, group=n)
    cb = anim_utils.action_get_channelbag_for_slot(act, ad.action_slot)
    for fc in cb.fcurves:
        for kp in fc.keyframe_points: kp.interpolation = "LINEAR"
    ARM["me_clips"] = {k: list(v) for k, v in CLIPS.items()}
    ARM["me_run_speed"] = RUN_SPEED
    ARM["me_impact_frame"] = IMPACT_FRAME
    print(f"ME_RESULT baked frames={len(frames)} curves={len(cb.fcurves)} action={act.name}")
    return act


def export(path):
    sc = bpy.context.scene
    for o in sc.objects: o.select_set(False)
    body = bpy.data.objects["SM_MonkeyEnemy_Body"]
    ARM.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = ARM
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
                             add_leaf_bones=False, use_triangles=True, bake_anim=True, bake_anim_use_all_actions=False,
                             bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                             bake_anim_step=1.0, bake_anim_simplify_factor=0.0, use_armature_deform_only=True,
                             use_mesh_modifiers=True, axis_forward="-Z", axis_up="Y")
    print(f"ME_RESULT exported {path}")


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    bake()
    if "--save" in argv:
        bpy.ops.wm.save_mainfile()
        print("ME_RESULT saved", bpy.data.filepath)
    if "--export" in argv:
        export(bpy.path.abspath("//../../Assets/_Game/Art/Models/MonkeyEnemy/SM_MonkeyEnemy.fbx"))
