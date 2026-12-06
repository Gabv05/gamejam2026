# JAM-073 tutorial rock kit builder (Blender 4.4.1, headless).
# blender -b --factory-startup --python-exit-code 1 -P tr_build.py -- [--export]
# Builds every piece procedurally from a profile swept along a mitred lip path, in UNITY space (x right, y up, z forward),
# converted to Blender with U2B (measured with TR_AxisScaleTest.fbx: Blender (X,Y,Z) -> Unity (-X, Z, -Y)).
# Writes SourceArt/Blender/TutorialRocks.blend, and with --export: Assets/_Game/Art/Models/TutorialRocks/TR_*.fbx plus
# SourceArt/References/TutorialRocks/tr_colliders.json (Unity-space BoxColliders per prefab) and tr_stats.json.
import bpy, bmesh, sys, os, math, json, importlib
from mathutils import Vector, noise

sys.path.insert(0, os.path.dirname(__file__))
import tr_common as C
importlib.reload(C)

ROOT = "/Users/lewis/Documents/GameJam2026"
BLEND = ROOT + "/SourceArt/Blender/TutorialRocks.blend"
FBX_DIR = ROOT + "/Assets/_Game/Art/Models/TutorialRocks"
REF = ROOT + "/SourceArt/References/TutorialRocks"
EXPORT = "--export" in sys.argv


def U2B(x, y, z):
    return Vector((-x, -z, y))


def smooth(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


# ------------------------------------------------------------------ profiles
# A profile point: d = depth into the rock from the lip-edge line (m), y = height (m), amp = pillow displacement amplitude (m),
# grp = UV island ("front" or "back"), out = max outward push allowed (m) (keeps the visual behind the gameplay face).

def P(d, y, amp, grp="front", out=None, low=0.0):
    return dict(d=d, y=y, amp=amp, grp=grp, out=amp if out is None else out, low=low)


def cliff_profile():
    """Hanging lip at y=0, edge at d=0. Lower wall recessed 0.12 m under the lip (face collider at d=0), lip strip flat to d=0.5,
    upper wall from d=0.55 rising 3.6 m (no standing room), crown rolling back to d=1.8, flat hidden back, bottom at y=-5.5."""
    pts = [P(-0.22, -5.5, 0.05), P(-0.05, -5.2, 0.07), P(0.08, -4.8, 0.08)]
    y = -4.55
    while y < -0.5:
        a = 0.13 if y < -0.9 else 0.06
        pts.append(P(0.2 - 0.08 * smooth(-0.9, -0.5, y), y, a, out=0.17 if y < -0.9 else 0.1, low=0.05 if y < -1.2 else 0.0))
        y += 0.16
    pts += [P(0.1, -0.34, 0.02, out=0.02), P(0.045, -0.18, 0.0), P(0.008, -0.08, 0.0), P(0.0, -0.025, 0.0), P(0.02, 0.0, 0.0)]  # lip front, rounded
    pts += [P(0.12, 0.0, 0.0), P(0.25, 0.0, 0.0), P(0.38, 0.0, 0.0), P(0.5, 0.0, 0.0)]  # lip strip (level)
    pts += [P(0.56, 0.04, 0.01), P(0.6, 0.15, 0.03)]  # fillet into the upper wall
    y = 0.32
    while y < 3.3:
        t = (y - 0.32) / 2.98
        pts.append(P(0.62 + 0.22 * t, y, lerp(0.06, 0.2, smooth(0.0, 0.3, t)), out=0.05 + 0.15 * smooth(0.0, 0.4, t), low=0.15 * smooth(0.1, 0.45, t)))
        y += 0.16
    pts += [P(0.94, 3.45, 0.14, low=0.14), P(1.08, 3.58, 0.12, low=0.12), P(1.3, 3.64, 0.1, low=0.1), P(1.52, 3.62, 0.08, low=0.08), P(1.7, 3.52, 0.06)]
    for yy in (3.2, 2.4, 1.4, 0.4, -0.6, -1.6, -2.6, -3.6, -4.6, -5.5):
        pts.append(P(1.8, yy, 0.0 if yy <= -5.5 else 0.03, grp="back"))
    return pts


def cliff_flat_profile(base):
    """ClimbOut centre: same lip and lower wall, the upper wall and crown laid flat at y=0 back to d=1.8 (standing top)."""
    out = []
    upper = [i for i, p in enumerate(base) if p["grp"] == "front" and p["d"] >= 0.56]
    n = len(upper)
    for i, p in enumerate(base):
        q = dict(p)
        if i in upper:
            k = upper.index(i) / max(1, n - 1)
            q["d"] = 0.56 + k * (1.72 - 0.56)
            q["y"] = 0.0
            q["amp"] = 0.012
            q["out"] = 0.012
            q["low"] = 0.0
        elif p["grp"] == "back" and p["y"] > 0.0:
            q["y"] = lerp(-0.05, -0.45, (3.2 - p["y"]) / 2.8)  # back edge rolls down just behind the standing top
            q["d"] = 1.8
        out.append(q)
    return out


def cliff_buttress_profile(base):
    """EndCap end: the lip closes into a buttress flush with the lip front (no strip)."""
    out = []
    zone = [i for i, p in enumerate(base) if p["grp"] == "front" and -0.5 < p["y"] < 3.3]
    y0, y1 = base[zone[0]]["y"], base[zone[-1]]["y"]
    for i, p in enumerate(base):
        q = dict(p)
        if i in zone:
            k = zone.index(i) / max(1, len(zone) - 1)
            q["y"] = lerp(y0, y1, k)  # spread evenly so no points coincide where the lip strip collapses
            q["d"] = 0.05 + 0.08 * max(0.0, q["y"]) / 3.3
            q["amp"] = 0.1
            q["out"] = 0.05
        out.append(q)
    return out


def vault_profile():
    """Long low pile: front face at d=0 (collider front), crest 1.1 m, crest flat 0.16..0.76, back face to d~0.92."""
    pts = [P(-0.14, -0.25, 0.04), P(-0.1, 0.0, 0.07)]
    for y in (0.12, 0.24, 0.36, 0.48, 0.6, 0.72, 0.84, 0.94):
        pts.append(P(-0.08 + 0.06 * y, y, 0.075, out=0.07))
    pts += [P(0.0, 1.03, 0.05), P(0.07, 1.09, 0.02), P(0.18, 1.1, 0.015), P(0.32, 1.1, 0.015), P(0.46, 1.1, 0.015), P(0.6, 1.1, 0.015), P(0.72, 1.09, 0.02), P(0.81, 1.03, 0.05)]
    for y in (0.94, 0.84, 0.72, 0.6, 0.48, 0.36, 0.24, 0.12):
        pts.append(P(0.86 + 0.06 * (1 - y), y, 0.075, out=0.07))
    pts += [P(0.94, 0.0, 0.07), P(0.98, -0.25, 0.04, grp="back")]
    return pts


def ledge_block_profile(lip=2.7):
    """Outcrop: front face (collider at d=0) to a grab lip at `lip`, flat mossy top 1.8 m deep, a 1.4 m step behind, back to the ground."""
    pts = [P(0.28, -0.3, 0.05), P(0.18, 0.0, 0.08)]
    y = 0.2
    while y < lip - 0.3:
        pts.append(P(0.15, y, 0.09, out=0.12))
        y += 0.2
    pts += [P(0.08, lip - 0.2, 0.02, out=0.02), P(0.02, lip - 0.08, 0.0), P(0.0, lip - 0.025, 0.0), P(0.03, lip, 0.0)]
    for d in (0.2, 0.45, 0.7, 0.95, 1.2, 1.45, 1.7):
        pts.append(P(d, lip, 0.012))
    pts += [P(1.86, lip - 0.06, 0.04), P(1.95, lip - 0.35, 0.08), P(1.98, lip - 0.75, 0.08), P(2.0, 1.75, 0.07), P(2.08, 1.5, 0.04),
            P(2.3, 1.42, 0.015), P(2.6, 1.42, 0.015), P(2.85, 1.38, 0.03), P(3.0, 1.2, 0.07), P(3.08, 0.8, 0.08), P(3.14, 0.4, 0.08), P(3.2, 0.0, 0.06),
            P(3.24, -0.3, 0.0, grp="back")]
    return pts


# ------------------------------------------------------------------ pillow strata displacement

def pillow(s, y, d, seed, cell=0.85, band=0.7):
    """0 in cracks between stacked blocks, 1 in a block's middle (rounded). s = along the path, y = height, d = depth."""
    # horizontal strata of elongated rounded blocks (BK cliffs): band bulge with a rounded top, cracks between blocks
    yw = y + 0.2 * noise.noise(Vector((s * 0.3 + seed * 3.1, y * 0.25, 11.0 + seed)))
    b = yw / band
    bi = math.floor(b)
    f = b - bi
    bulge = math.sin(math.pi * min(1.0, max(0.0, f)) ** 0.8) ** 0.55
    dist, _ = noise.voronoi(Vector((s / (cell * 1.5) + seed * 7.3, bi * 1.37 + 0.5, d / cell + seed * 1.9)), distance_metric="DISTANCE")
    crack = (dist[1] - dist[0]) * cell * 0.75
    return min(bulge, math.sqrt(smooth(0.0, 0.3, crack)))


def displacement(s, y, d, L, seed, amp, low, band, cell):
    """Pillow field cross-faded at both module ends to a canonical field (seed 0) indexed from that end, so any two modules join."""
    def field(ss, sd):
        v = (pillow(ss, y, d, sd, cell, band) - 0.55) * 2.0 * amp
        v += low * noise.noise(Vector((ss * 0.28 + sd * 5.0, y * 0.22, d * 0.3 + 3.0)))
        v += 0.25 * amp * noise.noise(Vector((ss * 2.1, y * 2.1, d * 2.1 + sd)))
        return v
    w0 = 1.0 - smooth(0.0, 1.1, s)
    w1 = smooth(L - 1.1, L, s)
    v = field(s, seed)
    if w0 > 0:
        v = lerp(v, field(s, 0), w0)
    if w1 > 0:
        v = lerp(v, field(s - L, 0), w1)
    jc = 1.0 - smooth(0.0, 0.26, min(s, L - s))  # vertical crevice at the joints
    return lerp(v, -0.85 * amp, jc)


# ------------------------------------------------------------------ sweep

def left(t):
    return Vector((-t.y, t.x))  # rock side of a path segment in the XZ plane (2D vec (x, z))


def offset_point(path, seg, frac, d):
    """Point at fraction `frac` of segment `seg` of the path offset by depth d (mitred joints). 2D (x, z)."""
    a, b = path[seg], path[seg + 1]
    t = (b - a).normalized()
    n = left(t)
    def joint(k):
        if k == 0:
            return path[0] + left((path[1] - path[0]).normalized()) * d
        if k == len(path) - 1:
            return path[-1] + left((path[-1] - path[-2]).normalized()) * d
        na = left((path[k] - path[k - 1]).normalized()); nb = left((path[k + 1] - path[k]).normalized())
        return path[k] + (na + nb) * (d / (1.0 + na.dot(nb)))
    return joint(seg).lerp(joint(seg + 1), frac)


def build_piece(name, path2d, profile_fn, step=0.25, seed=1, uv_scale=0.07, uv_origin=(0.03, 0.03), band=0.7, cell=0.85,
                taper=None, caps=True):
    """path2d: list of (x, z) lip-edge points (Unity). profile_fn(s, L) -> list of profile points for the station at arc length s.
    taper: optional dict(start=(x,z), end=(x,z), anchor=(d, y), k=0.35, steps=4): extra stations after the last path point where the
    profile shrinks toward `anchor`, ending in a cap (rounded visual end)."""
    path = [Vector(p) for p in path2d]
    seglen = [(path[i + 1] - path[i]).length for i in range(len(path) - 1)]
    L = sum(seglen)
    stations = []  # (seg, frac, s)
    acc = 0.0
    for i, sl in enumerate(seglen):
        n = max(1, math.ceil(sl / step))
        for j in range(n + (1 if i == len(seglen) - 1 else 0)):
            stations.append((i, j / n, acc + sl * j / n))
        acc += sl
    rows = []  # per station: list of (pos Unity Vector3, profile point, s)
    for seg, frac, s in stations:
        prof = profile_fn(s, L)
        row = []
        for p in prof:
            q = offset_point(path, seg, frac, p["d"])
            row.append((Vector((q.x, p["y"], q.y)), p, s))
        rows.append(row)
    if taper:
        last = rows[-1]
        tdir = (path[-1] - path[-2]).normalized()
        for k in range(1, taper["steps"] + 1):
            f = k / taper["steps"]
            kk = lerp(1.0, taper["k"], f * f)
            adv = taper["length"] * math.sin(f * math.pi / 2)
            row = []
            for pos, p, s in last:
                d = taper["anchor"][0] + (p["d"] - taper["anchor"][0]) * kk
                yy = taper["anchor"][1] + (p["y"] - taper["anchor"][1]) * kk
                q = path[-1] + left(tdir) * d + tdir * adv
                pp = dict(p); pp["amp"] = max(p["amp"], 0.06) * (1 - 0.5 * f)
                row.append((Vector((q.x, yy, q.y)), pp, L + adv))
            rows.append(row)
    nprof = len(rows[0])
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    verts = [[bm.verts.new(U2B(*pos)) for pos, p, s in row] for row in rows]
    bm.verts.ensure_lookup_table()
    uvl = bm.loops.layers.uv.new("UVMap")
    faces = []
    for r in range(len(rows) - 1):
        for i in range(nprof):
            j = (i + 1) % nprof
            f = bm.faces.new((verts[r][i], verts[r][j], verts[r + 1][j], verts[r + 1][i]))
            faces.append((f, r, i, j))
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=[f for f, *_ in faces])
    bm.normal_update()
    # displacement along vertex normals (strip faces only; caps come later)
    disp = []
    for r, row in enumerate(rows):
        for i, (pos, p, s) in enumerate(row):
            v = verts[r][i]
            if p["amp"] <= 0 and p["low"] <= 0:
                disp.append((v, 0.0)); continue
            sc = min(s, L)
            val = displacement(sc, p["y"], p["d"], L, seed, p["amp"], p["low"], band, cell)
            val = min(val, p["out"])
            disp.append((v, val))
    for v, val in disp:
        v.co += v.normal * val
    # UVs: front island continuous (U ping-pong along the path so every module end is the same atlas column, V up the profile);
    # back+bottom island; taper rows continue U. V = base profile arc length per group.
    prof0 = rows[0]
    vacc = {"front": [0.0] * nprof, "back": [0.0] * nprof}
    run = {"front": 0.0, "back": 0.0}
    for i in range(nprof):
        g = prof0[i][1]["grp"]
        if i > 0 and prof0[i - 1][1]["grp"] == g:
            a, b = prof0[i - 1][1], prof0[i][1]
            run[g] += math.hypot(b["d"] - a["d"], b["y"] - a["y"])
        vacc[g][i] = run[g]
    def U(s):
        return s
    uo = Vector(uv_origin)
    back_off = Vector((uv_origin[0] + (L + 0.7) * uv_scale + 0.04, uv_origin[1]))
    for f, r, i, j in faces:
        g = prof0[i][1]["grp"]
        if prof0[j][1]["grp"] != g and j != 0:
            g = prof0[j][1]["grp"]
        for loop in f.loops:
            ri = r if loop.vert in (verts[r][i], verts[r][j]) else r + 1
            ii = i if loop.vert in (verts[r][i], verts[r + 1][i]) else j
            s = rows[ri][ii][2]
            vv = vacc[g][ii] if not (ii == 0 and g == "back") else run["back"] + math.hypot(prof0[-1][1]["d"] - prof0[0][1]["d"], prof0[-1][1]["y"] - prof0[0][1]["y"])
            o = uo if g == "front" else back_off
            us = uv_scale if g == "front" else uv_scale * min(1.0, (0.94 - back_off.x) / max(0.01, (L + 0.7) * uv_scale))  # hidden back island squeezed into 0-1
            loop[uvl].uv = (o.x + U(s) * us, o.y + vv * uv_scale)
    # caps (n-gon, planar UV in a corner of the atlas)
    capfaces = []
    if caps:
        for r in (0, len(rows) - 1):
            ring = verts[r] if r == 0 else list(reversed(verts[r]))
            try:
                cf = bm.faces.new(ring)
            except ValueError:
                continue
            capfaces.append(cf)
            for loop in cf.loops:
                k = verts[r].index(loop.vert)
                pos, p, s = rows[r][k]
                loop[uvl].uv = (0.70 + p["d"] * uv_scale, 0.03 + (p["y"] + 6.0) * uv_scale * 0.5)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        for cf in capfaces:
            for e in cf.edges:
                e.smooth = False
    for f in bm.faces:
        f.smooth = f not in capfaces
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.get(name)
    if o:
        bpy.data.objects.remove(o)
    o = bpy.data.objects.new(name, me)
    return o, L


# ------------------------------------------------------------------ pieces

def cliff_straight(name, seed):
    base = cliff_profile()
    return build_piece(name, [(-2, 0), (2, 0)], lambda s, L: base, seed=seed, step=0.18)


def cliff_outside(name, seed):
    base = cliff_profile()
    return build_piece(name, [(-2, 0), (0, 0), (0, 2)], lambda s, L: base, seed=seed, step=0.18)


def cliff_inside(name, seed):
    base = cliff_profile()
    return build_piece(name, [(-2, 0), (0, 0), (0, -2)], lambda s, L: base, seed=seed, step=0.18)


def cliff_climbout(name, seed):
    base = cliff_profile()
    flat = cliff_flat_profile(base)
    def prof(s, L):
        x = s - 2.0
        h = smooth(0.75, 1.85, abs(x))  # 0 = flat standing top, 1 = full upper wall
        out = []
        for a, b in zip(flat, base):
            q = dict(b)
            for k in ("d", "y", "amp", "out", "low"):
                q[k] = lerp(a[k], b[k], h)
            out.append(q)
        return out
    return build_piece(name, [(-2, 0), (2, 0)], prof, seed=seed, step=0.18)


def cliff_endcap(name, seed, mirror=False):
    base = cliff_profile()
    butt = cliff_buttress_profile(base)
    def prof(s, L):
        # s from the open (snapping) end; lip runs 1.55 m then closes into the buttress by s = 1.75
        h = smooth(1.45, 1.8, s)
        out = []
        for a, b in zip(base, butt):
            q = dict(a)
            for k in ("d", "y", "amp", "out"):
                q[k] = lerp(a[k], b[k], h)
            out.append(q)
        return out
    o, L = build_piece(name, [(-2, 0), (0, 0)], prof, seed=seed, step=0.18,
                       taper=dict(anchor=(1.1, -0.8), k=0.55, steps=4, length=0.55))
    if mirror:
        # mirror Unity x (= Blender -X): flip Blender X and fix winding
        me = o.data
        for v in me.vertices:
            v.co.x = -v.co.x
        me.flip_normals()
    return o, L


def vault_mid(name, seed, length=4.0):
    prof = vault_profile()
    return build_piece(name, [(-length / 2, 0), (length / 2, 0)], lambda s, L: prof, seed=seed, step=0.12, uv_scale=0.15,
                       band=0.36, cell=0.5)


def vault_end(name, seed):
    prof = vault_profile()
    def p(s, L):
        # 2 m: full height for the first 0.8 m (snapping end), then the pile slumps to 0.35 m at the free end
        k = lerp(1.0, 0.32, smooth(0.6, 2.0, s))
        out = []
        for q in prof:
            r = dict(q)
            r["y"] = q["y"] * k if q["y"] > 0 else q["y"]
            r["d"] = lerp(q["d"], 0.42 + (q["d"] - 0.42) * 1.15, 1 - k)  # spread a little as it slumps
            out.append(r)
        return out
    return build_piece(name, [(-1.0, 0), (1.0, 0)], p, seed=seed, step=0.12, uv_scale=0.15, band=0.36, cell=0.5,
                       taper=dict(anchor=(0.42, -0.1), k=0.5, steps=3, length=0.35))


def ledge_block(name, seed, lip=2.7):
    prof = ledge_block_profile(lip)
    anchor = (1.5, 0.5)
    def p(s, L):
        # full profile over the middle 4 m (x -2..2, the collider), rounded shoulders over the outer 0.65 m at each end
        e = min(s, L - s)
        k = lerp(0.45, 1.0, math.sin(min(1.0, e / 0.65) * math.pi / 2))
        out = []
        for q in prof:
            r = dict(q)
            r["d"] = anchor[0] + (q["d"] - anchor[0]) * k
            r["y"] = q["y"] if q["y"] <= 0 else anchor[1] + (q["y"] - anchor[1]) * k
            if k < 0.999:
                r["amp"] = max(q["amp"], 0.07)
                r["out"] = max(q["out"], 0.07)
            out.append(r)
        return out
    return build_piece(name, [(-2.65, 0), (2.65, 0)], p, seed=seed, step=0.2, uv_scale=0.08)


# ------------------------------------------------------------------ colliders (Unity space, local to the prefab root)

def box(name, mn, mx, refuse=None):
    c = [(a + b) / 2 for a, b in zip(mn, mx)]
    s = [b - a for a, b in zip(mn, mx)]
    d = dict(name=name, center=[round(v, 4) for v in c], size=[round(v, 4) for v in s])
    if refuse:
        d["refuse"] = refuse
    return d


LIP_D = 0.62   # lip slab depth (extends 0.12 under the rock so the landing-support ray finds the lip top)
ROCK_D0 = 0.5  # face of the rock above the lip (lip depth 0.5 m)
BOT, TOP, BACK = -5.5, 3.5, 1.8

COLLIDERS = {
    "TR_CliffLedge_Straight_A": [box("Col_LipFront", (-2, BOT, 0), (2, 0, LIP_D)), box("Col_Rock", (-2, BOT, ROCK_D0), (2, TOP, BACK))],
    "TR_CliffLedge_Straight_B": [box("Col_LipFront", (-2, BOT, 0), (2, 0, LIP_D)), box("Col_Rock", (-2, BOT, ROCK_D0), (2, TOP, BACK))],
    "TR_CliffLedge_OutsideCorner": [box("Col_LipFront_A", (-2, BOT, 0), (0, 0, LIP_D)), box("Col_LipFront_B", (-LIP_D, BOT, 0), (0, 0, 2)),
                                    box("Col_Rock_A", (-2, BOT, ROCK_D0), (-ROCK_D0, TOP, BACK)), box("Col_Rock_B", (-BACK, BOT, ROCK_D0), (-ROCK_D0, TOP, 2))],
    "TR_CliffLedge_InsideCorner": [box("Col_LipFront_A", (-2, BOT, 0), (LIP_D, 0, LIP_D)), box("Col_LipFront_B", (0, BOT, -2), (LIP_D, 0, LIP_D)),
                                   box("Col_Rock_A", (-2, BOT, ROCK_D0), (BACK, TOP, BACK)), box("Col_Rock_B", (ROCK_D0, BOT, -2), (BACK, TOP, BACK))],
    "TR_CliffLedge_ClimbOut": [box("Col_Floor", (-2, BOT, 0), (2, 0, BACK)), box("Col_Rock_L", (-2, BOT, ROCK_D0), (-1.25, TOP, BACK)),
                               box("Col_Rock_R", (1.25, BOT, ROCK_D0), (2, TOP, BACK))],
    # EndCap R: lip from x=-2 to the buttress at x=-0.35; the buttress fills to the lip front plane, full height, so no hidden top under it.
    "TR_CliffLedge_EndCap_R": [box("Col_LipFront", (-2, BOT, 0), (-0.35, 0, LIP_D)), box("Col_Rock", (-2, BOT, ROCK_D0), (-0.35, TOP, BACK)),
                               box("Col_Buttress", (-0.35, BOT, 0), (0.25, TOP, BACK))],
    "TR_CliffLedge_EndCap_L": [box("Col_LipFront", (0.35, BOT, 0), (2, 0, LIP_D)), box("Col_Rock", (0.35, BOT, ROCK_D0), (2, TOP, BACK)),
                               box("Col_Buttress", (-0.25, BOT, 0), (0.35, TOP, BACK))],
    "TR_VaultPile_Mid4": [box("Col_Pile", (-2, 0, -0.04), (2, 1.1, 0.84))],
    "TR_VaultPile_Mid2": [box("Col_Pile", (-1, 0, -0.04), (1, 1.1, 0.84))],
    "TR_VaultPile_End": [box("Col_Pile", (-1, 0, -0.04), (0.2, 1.1, 0.84)), box("Col_PileLow", (0.2, 0, 0.05), (0.9, 0.55, 0.78))],
    "TR_LedgeBlock": [box("Col_Block", (-2, 0, 0), (2, 2.7, 1.86)), box("Col_Step", (-2, 0, 1.86), (2, 1.42, 3.05))],
}

# pivot convention per prefab (for the handoff)
PIVOTS = {
    "cliff": "lip edge centre at y=0 (lip top), lip runs along local X, wall face toward -Z, rock in +Z; snap on a 4 m grid",
    "vault": "ground at y=0, front face line at z=0 centred on X; pile runs along X, crest 1.1 m, back face toward +Z",
    "ledge": "ground at y=0 under the lip edge centre; lip 2.7 m, face toward -Z, top 1.86 m deep, 1.42 m step behind",
}


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"; sc.unit_settings.scale_length = 1.0
    col = bpy.data.collections.new("TR_Runtime"); sc.collection.children.link(col)
    m_cliff = C.bk_material("JungleCliff", "JungleCliff")
    m_boulder = C.bk_material("JungleBoulder_3", "JungleBoulder_3")
    pieces = [
        ("TR_CliffLedge_Straight_A", lambda n: cliff_straight(n, 1), m_cliff, "cliff"),
        ("TR_CliffLedge_Straight_B", lambda n: cliff_straight(n, 2), m_cliff, "cliff"),
        ("TR_CliffLedge_OutsideCorner", lambda n: cliff_outside(n, 3), m_cliff, "cliff"),
        ("TR_CliffLedge_InsideCorner", lambda n: cliff_inside(n, 4), m_cliff, "cliff"),
        ("TR_CliffLedge_ClimbOut", lambda n: cliff_climbout(n, 5), m_cliff, "cliff"),
        ("TR_CliffLedge_EndCap_R", lambda n: cliff_endcap(n, 6), m_cliff, "cliff"),
        ("TR_CliffLedge_EndCap_L", lambda n: cliff_endcap(n, 6, mirror=True), m_cliff, "cliff"),
        ("TR_VaultPile_Mid4", lambda n: vault_mid(n, 7, 4.0), m_boulder, "vault"),
        ("TR_VaultPile_Mid2", lambda n: vault_mid(n, 8, 2.0), m_boulder, "vault"),
        ("TR_VaultPile_End", lambda n: vault_end(n, 9), m_boulder, "vault"),
        ("TR_LedgeBlock", lambda n: ledge_block(n, 10), m_cliff, "ledge"),
    ]
    stats = {}
    x = 0.0
    for name, fn, mat, kind in pieces:
        o, L = fn(name)
        col.objects.link(o)
        o.data.materials.clear(); o.data.materials.append(mat)
        tri = o.modifiers.new("Triangulate", "TRIANGULATE"); tri.quad_method = "BEAUTY"; tri.keep_custom_normals = True
        o["pivot"] = PIVOTS[kind]
        dg = bpy.context.evaluated_depsgraph_get()
        ev = o.evaluated_get(dg).data
        tris = sum(len(p.vertices) - 2 for p in ev.polygons)
        bb = [Vector(c) for c in o.bound_box]
        mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb))); mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        # Unity-space size: x = -X, y = Z, z = -Y
        stats[name] = dict(tris=tris, verts=len(o.data.vertices), path_len=round(L, 3),
                           unity_min=[round(-mx.x, 3), round(mn.z, 3), round(-mx.y, 3)], unity_max=[round(-mn.x, 3), round(mx.z, 3), round(-mn.y, 3)],
                           material=mat.name, colliders=COLLIDERS[name], pivot=PIVOTS[kind])
        o.location.x = x  # review layout only; zeroed at export
        x -= 7.0
    os.makedirs(REF, exist_ok=True)
    if EXPORT:
        os.makedirs(FBX_DIR, exist_ok=True)
        for name, *_ in pieces:
            o = bpy.data.objects[name]
            keep = o.location.copy(); o.location = (0, 0, 0)
            bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
            bpy.ops.export_scene.fbx(filepath=f"{FBX_DIR}/{name}.fbx", use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                                     axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH"}, use_mesh_modifiers=True,
                                     mesh_smooth_type="FACE", use_tspace=True, add_leaf_bones=False, path_mode="STRIP", embed_textures=False)
            o.location = keep
        with open(REF + "/tr_colliders.json", "w") as f:
            json.dump({k: v["colliders"] for k, v in stats.items()}, f, indent=1)
    with open(REF + "/tr_stats.json", "w") as f:
        json.dump(stats, f, indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    print("RESULT " + json.dumps({k: dict(tris=v["tris"], umin=v["unity_min"], umax=v["unity_max"]) for k, v in stats.items()}))


if __name__ == "__main__":
    main()
