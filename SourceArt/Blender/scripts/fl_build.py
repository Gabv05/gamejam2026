# JAM-079 TR_FallenLog: fallen jungle trunk the river rope ties onto (Blender 4.4.1, headless).
# blender -b --factory-startup --python-exit-code 1 -P fl_build.py -- [--export]
# Built procedurally in UNITY space (x along the trunk, y up, z across the river), converted with U2B like the JAM-073 kit
# (FBX axis_forward -Z, axis_up Y, bake_space_transform; Unity importer bakeAxisConversion off).
# Pivot (origin) = rope tie point on the underside of the wrap = Unity (-383.6, 40.6, 319.0) in the concept scene.
# Root end at local x -19.9 (world -403.5), snapped end at +13.6 (world -370.0).
# Material follows BK KapokierTrunk (BK_VegetationTrunk): UV0 in bark tiles (3 around), vertex colour R 0, G 1 (no wind),
# B moss mask 0..1 (M_TR_FallenLogBark sets _LayerContrast 1: moss from about 0.4, full by 0.6), A 1 (occlusion).
# Writes SourceArt/Blender/TutorialProps.blend, SourceArt/References/TutorialProps/fl_stats.json,
# and with --export Assets/_Game/Art/Models/TutorialRocks/TR_FallenLog.fbx (trunk + child TR_FallenLog_RopeWrap).
import bpy, bmesh, math, random, sys, os, json
from mathutils import Vector, noise

ROOT = "/Users/lewis/Documents/GameJam2026"
BLEND = ROOT + "/SourceArt/Blender/TutorialProps.blend"
FBX = ROOT + "/Assets/_Game/Art/Models/TutorialRocks/TR_FallenLog.fbx"
REF = ROOT + "/SourceArt/References/TutorialProps"
BKJ = ROOT + "/Assets/BK/PureNature_Jungle"
ROPE_TEX = ROOT + "/Assets/_Game/Art/Textures/Rope"
EXPORT = "--export" in sys.argv

X0, X1 = -19.9, 13.6          # root end, snapped end (local Unity x)
L = X1 - X0
SIDES = 16
TILES_U = 3                   # bark tiles around the trunk
TILE_V = 2.0 * (2 * math.pi * 0.6) / TILES_U   # 2.51 m: keeps the 1024x2048 bark square at the anchor radius
UNDER0 = 0.16                 # trunk underside above the pivot at the anchor
ROPE_R = 0.025                # wrap rope radius (swing rope is 0.02)
MIN_Y = -0.28                 # nothing below this (brief: <= 0.3 m below the underside)
random.seed(79)


def U2B(v):
    return Vector((-v[0], -v[2], v[1]))


def smooth(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def dirv(th):                 # cross-section direction, th 0 = up (+y), pi/2 = +z
    return Vector((0.0, math.cos(th), math.sin(th)))


# ------------------------------------------------------------------ trunk field
def r0(x):
    s = (x - X0) / L
    return 0.80 - 0.35 * s


_zc0 = 0.20 * math.sin(0.6) + 0.12 * math.sin(2.0)


def centre(x):
    z = 0.20 * math.sin(2 * math.pi * x / 23 + 0.6) + 0.12 * math.sin(2 * math.pi * x / 8.7 + 2.0) - _zc0
    under = UNDER0 + 0.00088 * x * x + 0.04 * math.sin(2 * math.pi * x / 6.1 + 1.0) * (1 - math.exp(-x * x / 4))
    return Vector((x, under + r0(x), z))


BURLS = [(-12.3, 1.2, 0.12, 0.5), (-4.6, -0.9, 0.09, 0.4), (6.8, 2.2, 0.10, 0.45), (10.5, 0.4, 0.08, 0.35), (-16.9, -2.0, 0.10, 0.5)]


def flare(x, th):
    fs = max(0.0, 1 - (x - X0) / 2.8)
    lobe = (0.5 + 0.5 * math.cos(5 * th + 0.4)) ** 1.5
    return 1 + 0.6 * fs * fs * (0.35 + 0.65 * lobe)


def radius(x, th):
    p = Vector((x * 0.35, math.cos(th) * 0.9, math.sin(th) * 0.9))
    bumps = 0.075 * noise.noise(p) + 0.06 * noise.noise(Vector((x * 0.13, 7.3, 2.1)))   # local bumps + slow girth wobble
    ph = 0.08 * x + 0.9 * noise.noise(Vector((x * 0.5, 3.1, 1.7)))
    groove = -0.05 * (0.5 + 0.5 * math.cos(8 * th + ph)) ** 3
    burl = 0.0
    for bx, bt, a, sz in BURLS:
        da = math.atan2(math.sin(th - bt), math.cos(th - bt))
        burl += a * math.exp(-((x - bx) ** 2 + (da * r0(x)) ** 2) / (sz * sz))
    w = 0.35 + 0.65 * smooth(0.4, 1.2, abs(x))
    return r0(x) * flare(x, th) * (1 + w * (bumps + groove + burl))


def surf(x, th, extra=0.0):
    return centre(x) + dirv(th) * (radius(x, th) + extra)


# ------------------------------------------------------------------ bmesh helpers
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.col = self.bm.loops.layers.float_color.new("Col")
        self.moss = {}            # vert -> moss value override (0..1), else from normal

    def vert(self, p, moss=None):
        v = self.bm.verts.new(U2B(p))
        if moss is not None:
            self.moss[v] = moss
        return v

    def face(self, vs, uvs):
        f = self.bm.faces.new(vs)
        for l, uv in zip(f.loops, uvs):
            l[self.uv].uv = uv
        return f

    def tube(self, rings, uvs, cap0=None, cap1=None, cap_uv=None, moss=None):
        """rings: list of lists of n points; uvs: list of lists of n+1 (u, v). cap0/cap1: centre points or None."""
        n = len(rings[0])
        vs = [[self.vert(p, moss) for p in r] for r in rings]
        for i in range(len(rings) - 1):
            for j in range(n):
                k = (j + 1) % n
                self.face([vs[i][j], vs[i][k], vs[i + 1][k], vs[i + 1][j]],
                          [uvs[i][j], uvs[i][j + 1], uvs[i + 1][j + 1], uvs[i + 1][j]])
        for cap, ring, rev in ((cap0, 0, True), (cap1, len(rings) - 1, False)):
            if cap is None:
                continue
            c = self.vert(cap[0], cap[1] if len(cap) > 1 else moss)
            for j in range(n):
                k = (j + 1) % n
                a, b = vs[ring][j], vs[ring][k]
                fu = cap_uv or (lambda p: (0.5, 0.5))
                self.face([a, b, c], [fu(rings[ring][j]), fu(rings[ring][k]), fu(cap[0])])
        return vs


def frame(d):
    d = d.normalized()
    up = Vector((0, 1, 0)) if abs(d.y) < 0.9 else Vector((1, 0, 0))
    a = d.cross(up).normalized()
    b = a.cross(d).normalized()
    return a, b


def sweep(path, radii, sides, u_tiles=1.0, v_len=TILE_V, jag=0.0):
    """Rings around a polyline; returns rings, uvs. jag: random length jitter on the last ring (broken tip)."""
    rings, uvs, acc = [], [], 0.0
    for i, (p, r) in enumerate(zip(path, radii)):
        d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)])
        a, b = frame(d)
        if i:
            acc += (p - path[i - 1]).length
        ring = []
        for j in range(sides):
            t = 2 * math.pi * j / sides
            q = p + (a * math.cos(t) + b * math.sin(t)) * r
            if jag and i == len(path) - 1:
                q = q + d.normalized() * random.uniform(-jag, jag)
            ring.append(q)
        rings.append(ring)
        uvs.append([(u_tiles * j / sides, acc / v_len) for j in range(sides + 1)])
    return rings, uvs


# ------------------------------------------------------------------ parts
def build_trunk(B):
    xs, x = [], X0
    while x < X1 - 1e-6:
        xs.append(x)
        if x < X0 + 3.0:
            x += 0.28
        elif abs(x) < 1.3:
            x += 0.22
        elif x > X1 - 1.6:
            x += 0.25
        else:
            x += 0.55
    xs.append(X1)
    ths = [2 * math.pi * j / SIDES + math.pi for j in range(SIDES)]   # seam (u 0/3) on the underside, j 0 = down
    rings, uvs, acc = [], [], 0.0
    prev = None
    for x in xs:
        ring = []
        for th in ths:
            p = surf(x, th)
            if p.y < MIN_Y + 0.02:
                p.y = MIN_Y + 0.02
            ring.append(p)
        c = centre(x)
        if prev is not None:
            acc += (c - prev).length
        prev = c
        rings.append(ring)
        uvs.append([(TILES_U * j / SIDES, acc / TILE_V) for j in range(SIDES + 1)])
    # root plate: torn, soil and moss (moss 1)
    c0 = centre(X0)
    root_rings = [[c0 + (p - c0) * 0.78 + Vector((-0.14, 0, 0)) for p in rings[0]],
                  [c0 + (p - c0) * 0.42 + Vector((-0.24, 0, 0)) for p in rings[0]]]

    allr = [root_rings[1], root_rings[0]] + rings
    # the cylindrical v continues backwards over the plate rings so the bark flows over the lip
    au =[[(TILES_U * j / SIDES, -0.10) for j in range(SIDES + 1)], [(TILES_U * j / SIDES, -0.05) for j in range(SIDES + 1)]] + uvs
    # snapped end: jagged teeth, break face, recessed core
    cE = centre(X1)
    teeth, inner = [], []
    for j, p in enumerate(rings[-1]):
        up = (p - cE).normalized().y
        long_ = random.uniform(0.25, 0.85) if (j % 2 == 0 and up > -0.2) else random.uniform(0.04, 0.22)
        q = cE + (p - cE) * 0.82
        q.x = X1 + long_
        teeth.append(q)
        r = cE + (p - cE) * 0.42
        r.x = X1 + random.uniform(-0.06, 0.12)
        inner.append(r)
    ur = uvs[-1]
    allr += [teeth, inner]
    au += [[(u, v + 0.18) for u, v in ur], [(u, v + 0.25) for u, v in ur]]
    vs = B.tube(allr, au, cap0=(c0 + Vector((-0.2, 0, 0)), 1.0), cap1=(cE + Vector((0.02, 0, 0)), 0.0),
                cap_uv=lambda p: ((p.z - c0.z) / 1.2 + 0.5, (p.y - c0.y) / 1.2 + 0.5))
    for v in vs[0] + vs[1]:
        B.moss[v] = 1.0
    for v in vs[-1] + vs[-2]:
        B.moss[v] = 0.0
    return rings


def build_root_stubs(B):
    out = []
    for th in (0.05, 0.95, 1.85, -1.8, -0.9, 2.35):   # none straight down; the MIN_Y lift below handles the low ones
        x = X0 + random.uniform(0.15, 0.7)
        base = surf(x, th)
        radial = dirv(th)
        out_d = (radial * 0.95 + Vector((-0.25, 0.0, 0.0))).normalized()          # leaves the flare sideways...
        back_d = (radial * 0.55 + Vector((-0.8, 0.0, 0.0))).normalized()          # ...then bends back like a torn root
        ln = random.uniform(0.9, 1.4)
        r_base = random.uniform(0.28, 0.36)
        start = base - radial * 0.45
        path, radii = [], []
        n = 6
        p = start.copy()
        for i in range(n):
            t = i / (n - 1)
            path.append(p.copy())
            radii.append(r_base * (1 - 0.72 * t ** 0.8))
            d = out_d.lerp(back_d, t).normalized()
            p = p + d * ((ln + 0.45) / (n - 1)) + Vector((0, -0.05 * t, 0))
        lo = min(p.y - r for p, r in zip(path, radii))
        if lo < MIN_Y:
            path = [p + Vector((0, MIN_Y - lo + 0.01, 0)) * (i / (n - 1)) for i, p in enumerate(path)]
        rings, uvs = sweep(path, radii, 7, u_tiles=1.0, jag=0.09)
        B.tube(rings, uvs, cap0=(path[0],), cap1=(path[-1] + (path[-1] - path[-2]).normalized() * 0.03,), cap_uv=lambda p: (0.5, 0.5))
        out.append(dict(theta=round(th, 2), length=round(ln, 2)))
    return out


BRANCHES = [(-14.2, 0.5, 0.55, 0.11), (-8.6, -1.0, 0.45, 0.10), (-3.4, 0.25, 0.32, 0.08), (5.2, 1.15, 0.50, 0.09), (9.4, -0.6, 0.40, 0.08)]


def build_branch_stubs(B):
    out = []
    for x, th, ln, r in BRANCHES:
        radial = dirv(th)
        R = radius(x, th)
        d = (radial + Vector((0.35, 0, 0))).normalized()
        start = centre(x) + radial * (R * 0.55)
        surface = centre(x) + radial * R
        total = (R - R * 0.55) + ln
        path = [start + d * total * t for t in (0, 0.4, 0.55, 0.8, 1.0)]
        radii = [r * 2.1, r * 1.9, r * 1.45, r * 1.25, r * 1.05]     # collar where it meets the trunk, broken stub beyond
        rings, uvs = sweep(path, radii, 7, u_tiles=1.0, jag=0.06)
        B.tube(rings, uvs, cap0=(path[0],), cap1=(path[-1] + d * 0.02,), cap_uv=lambda p: (0.5, 0.5))
        tip = path[-1]
        out.append(dict(x=x, theta=th, beyond_surface=round(max((tip - centre(x)).dot(radial) - R, 0) + 0.0, 2),
                        tip_dist_from_surface=round((tip - surface).length, 2), up=round(d.y, 2)))
    return out


VINES = [(-15.6, -11.9, 1.75, 0.065, 0.3), (-6.9, -3.7, 1.5, 0.055, 2.0), (3.9, 7.7, 2.0, 0.06, 4.1), (-11.5, -9.6, 1.0, 0.045, 1.2)]


def build_vines(B):
    for xa, xb, turns, rv, ph in VINES:
        n = int(14 * turns) + 2
        path, radii = [], []
        for i in range(n):
            t = i / (n - 1)
            x = xa + (xb - xa) * t
            th = ph + 2 * math.pi * turns * t
            tuck = -0.03 if i in (0, n - 1) else rv * 0.6
            path.append(surf(x, th, tuck))
            radii.append(rv * (0.55 if i in (0, n - 1) else 0.85 + 0.3 * noise.noise(Vector((t * 6, rv * 50, 0.5)))))
        rings, uvs = sweep(path, radii, 6, u_tiles=0.5, v_len=0.6)
        B.tube(rings, uvs, cap0=(path[0],), cap1=(path[-1],), cap_uv=lambda p: (0.5, 0.5), moss=1.0)


def build_splinters(B):
    cE = centre(X1)
    for th, ln, w in ((0.25, 1.25, 0.09), (-0.75, 0.95, 0.07), (1.05, 0.8, 0.06)):
        radial = dirv(th)
        R = radius(X1, th)
        base = cE + radial * (R * 0.72) + Vector((-0.25, 0, 0))
        tip = cE + radial * (R * 0.66) + Vector((ln, 0.12 * radial.y + 0.05, 0))
        side = Vector((0, -radial.z, radial.y)) * w
        thick = radial * 0.045
        a0, a1, a2 = base - side, base + side, base + thick
        m = base.lerp(tip, 0.55)
        b0, b1, b2 = m - side * 0.6, m + side * 0.6, m + thick * 0.6
        rings = [[a0, a1, a2], [b0, b1, b2]]
        uvs = [[(0, 0), (0.33, 0), (0.66, 0), (1, 0)], [(0, 0.4), (0.33, 0.4), (0.66, 0.4), (1, 0.4)]]
        B.tube(rings, uvs, cap0=(base - radial * 0.03, 0.0), cap1=(tip, 0.0), cap_uv=lambda p: (0.5, 0.5), moss=0.0)


def build_wrap():
    """Rope wrap: 4 snug turns around the trunk at x 0, a hitch of two loops under it and a short tail down to the pivot (0,0,0)."""
    B = Builder()
    turns, pitch, sides = 4, 0.054, 6
    n = turns * 16 + 1
    path, radii = [], []
    for i in range(n):
        t = i / (n - 1)
        x = -pitch * turns / 2 + pitch * turns * t
        th = math.pi + 2 * math.pi * turns * t
        path.append(surf(x, th, ROPE_R * 0.55))
        radii.append(ROPE_R)
    rings, uvs = sweep(path, radii, sides, v_len=2 * math.pi * ROPE_R)
    B.tube(rings, uvs, cap0=(path[0],), cap1=(path[-1],), cap_uv=lambda p: (0.5, 0.5))
    bottom = surf(0.0, math.pi).y - ROPE_R * 1.55
    # hitch loops around the bottom of the bundle (axis along z)
    for xo in (-0.06, 0.0, 0.06):
        cen = Vector((xo, bottom + 0.018, 0.0))
        R, m = 0.064, 20
        lp, lr = [], []
        for i in range(m + 1):
            a = 2 * math.pi * i / m
            lp.append(cen + Vector((0.0, math.cos(a) * R, math.sin(a) * R * 0.75)))
            lr.append(0.023)
        lp[-1] = lp[0].copy()
        rings, uvs = sweep(lp, lr, sides, v_len=2 * math.pi * ROPE_R)
        B.tube(rings[:-1] + [rings[0]], uvs, cap_uv=lambda p: (0.5, 0.5))
    # tail: from inside the hitch down to the pivot; the swing rope continues from (0,0,0)
    for yc, R in ((bottom - 0.035, 0.036), (bottom - 0.075, 0.031)):      # seizing coils around the tail
        lp = [Vector((math.cos(a) * R, yc, math.sin(a) * R)) for a in [2 * math.pi * i / 16 for i in range(17)]]
        rings, uvs = sweep(lp, [0.021] * 17, sides, v_len=2 * math.pi * ROPE_R)
        B.tube(rings[:-1] + [rings[0]], uvs, cap_uv=lambda p: (0.5, 0.5))
    top = Vector((0, bottom + 0.02, 0))
    path = [top, top.lerp(Vector((0, 0, 0)), 0.5), Vector((0, 0.0 + 0.02, 0))]
    rings, uvs = sweep(path, [0.022, 0.021, 0.02], sides, v_len=2 * math.pi * ROPE_R)
    B.tube(rings, uvs, cap0=(top + Vector((0, 0.01, 0)),), cap1=(Vector((0, 0, 0)),), cap_uv=lambda p: (0.5, 0.5))
    return B, bottom


# ------------------------------------------------------------------ materials (Blender preview of the Unity materials)
def img(path, data=False):
    im = bpy.data.images.load(path, check_existing=True)
    if data:
        im.colorspace_settings.name = "Non-Color"
    return im


def bark_material():
    mat = bpy.data.materials.get("M_TR_FallenLogBark") or bpy.data.materials.new("M_TR_FallenLogBark")
    mat.use_nodes = True
    nt = mat.node_tree; nt.nodes.clear(); N = nt.nodes.new; Lk = nt.links.new
    out = N("ShaderNodeOutputMaterial"); bsdf = N("ShaderNodeBsdfPrincipled"); Lk(bsdf.outputs["BSDF"], out.inputs["Surface"])
    uv = N("ShaderNodeTexCoord")
    bark = N("ShaderNodeTexImage"); bark.image = img(BKJ + "/Models/Trees/Kapokier/KapokierTrunk_a.png"); Lk(uv.outputs["UV"], bark.inputs["Vector"])
    nrm = N("ShaderNodeTexImage"); nrm.image = img(BKJ + "/Models/Trees/Kapokier/KapokierTrunk_n.png", True); Lk(uv.outputs["UV"], nrm.inputs["Vector"])
    nm = N("ShaderNodeNormalMap"); Lk(nrm.outputs["Color"], nm.inputs["Color"]); Lk(nm.outputs["Normal"], bsdf.inputs["Normal"])
    sc = N("ShaderNodeMapping"); sc.inputs["Scale"].default_value = (1, 2, 1); Lk(uv.outputs["UV"], sc.inputs["Vector"])
    moss = N("ShaderNodeTexImage"); moss.image = img(BKJ + "/Textures/Surfaces/Moss_a.png"); Lk(sc.outputs["Vector"], moss.inputs["Vector"])
    at = N("ShaderNodeVertexColor"); at.layer_name = "Col"
    sep = N("ShaderNodeSeparateColor"); Lk(at.outputs["Color"], sep.inputs["Color"])
    mr = N("ShaderNodeMapRange"); mr.inputs["From Min"].default_value = 0.3; mr.inputs["From Max"].default_value = 0.6
    Lk(sep.outputs["Blue"], mr.inputs["Value"])
    mix = N("ShaderNodeMix"); mix.data_type = "RGBA"
    Lk(mr.outputs["Result"], mix.inputs["Factor"]); Lk(bark.outputs["Color"], mix.inputs[6]); Lk(moss.outputs["Color"], mix.inputs[7])
    Lk(mix.outputs[2], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.8
    return mat


def rope_material():
    mat = bpy.data.materials.get("RopeBraid") or bpy.data.materials.new("RopeBraid")
    mat.use_nodes = True
    nt = mat.node_tree; nt.nodes.clear(); N = nt.nodes.new; Lk = nt.links.new
    out = N("ShaderNodeOutputMaterial"); bsdf = N("ShaderNodeBsdfPrincipled"); Lk(bsdf.outputs["BSDF"], out.inputs["Surface"])
    uv = N("ShaderNodeTexCoord")
    t = N("ShaderNodeTexImage"); t.image = img(ROPE_TEX + "/Rope_BaseColor.png"); Lk(uv.outputs["UV"], t.inputs["Vector"]); Lk(t.outputs["Color"], bsdf.inputs["Base Color"])
    n = N("ShaderNodeTexImage"); n.image = img(ROPE_TEX + "/Rope_Normal.png", True); Lk(uv.outputs["UV"], n.inputs["Vector"])
    nm = N("ShaderNodeNormalMap"); Lk(n.outputs["Color"], nm.inputs["Color"]); Lk(nm.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = 0.85
    return mat


# ------------------------------------------------------------------ finish
def finish(B, name, mat, moss_default=True):
    bm = B.bm
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if e.is_manifold and e.calc_face_angle(0.0) > math.radians(62):
            e.smooth = False
    # vertex colour: R 0, G 1 (no wind), B moss, A 1
    for f in bm.faces:
        for l in f.loops:
            v = l.vert
            if v in B.moss:
                m = B.moss[v]
            elif moss_default:
                up = v.normal.z      # Blender z = Unity y
                p = v.co
                n1 = noise.noise(Vector((p.x * 0.38, p.y * 0.38, p.z * 0.38)))
                n2 = noise.noise(Vector((p.x * 1.6 + 5.0, p.y * 1.6, p.z * 1.6)))
                m = smooth(0.42, 0.78, 0.75 * up + 0.55 * n1 + 0.22 * n2)                       # broken patches, mostly on top
                m = max(m, smooth(0.25, 0.6, n1 + 0.3 * n2 + 0.35) * smooth(-(X0 + 4.5), -X0, p.x) * smooth(-0.5, 0.2, up))   # mossier root flare   # root flare: mossy except underneath (Blender x = -Unity x)
            else:
                m = 0.0
            l[B.col] = (0.0, 1.0, m, 1.0)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    me.materials.append(mat)
    return o


def unity_bounds(o):
    import numpy as np
    dg = bpy.context.evaluated_depsgraph_get()
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    a = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", a); a = a.reshape(-1, 3)
    mw = np.array(o.matrix_world)
    a = a @ mw[:3, :3].T + mw[:3, 3]
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    ev.to_mesh_clear()
    u = np.stack([-a[:, 0], a[:, 2], -a[:, 1]], 1)     # Unity x, y, z
    return u, tris


def main():
    import numpy as np
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"; sc.unit_settings.scale_length = 1.0
    col = bpy.data.collections.new("FL_Runtime"); sc.collection.children.link(col)
    B = Builder()
    build_trunk(B)
    roots = build_root_stubs(B)
    branches = build_branch_stubs(B)
    build_vines(B)
    build_splinters(B)
    log = finish(B, "TR_FallenLog", bark_material())
    col.objects.link(log)
    WB, wrap_bottom = build_wrap()
    wrap = finish(WB, "TR_FallenLog_RopeWrap", rope_material(), moss_default=False)
    col.objects.link(wrap)
    wrap.parent = log
    for o in (log, wrap):
        t = o.modifiers.new("Triangulate", "TRIANGULATE"); t.quad_method = "BEAUTY"; t.keep_custom_normals = True
    bpy.context.view_layer.update()
    ul, tl = unity_bounds(log)
    uw, tw = unity_bounds(wrap)
    # swing-arc zone: within 1.5 m of the anchor plane x = 0
    near = ul[np.abs(ul[:, 0]) < 1.5]
    stats = dict(
        tris_log=tl, tris_wrap=tw, tris_total=tl + tw,
        log_min=[round(float(v), 3) for v in ul.min(0)], log_max=[round(float(v), 3) for v in ul.max(0)],
        log_size=[round(float(v), 3) for v in ul.max(0) - ul.min(0)],
        wrap_min=[round(float(v), 3) for v in uw.min(0)], wrap_max=[round(float(v), 3) for v in uw.max(0)],
        trunk_underside_at_anchor=round(float(near[:, 1].min()), 3),
        diameter_root=round(2 * r0(X0), 2), diameter_anchor=round(2 * r0(0), 3), diameter_end=round(2 * r0(X1), 2),
        root_x_world=round(-383.6 + X0, 2), end_x_world=round(-383.6 + X1, 2), length=round(L, 2),
        global_min_y=round(float(min(ul[:, 1].min(), uw[:, 1].min())), 3),
        root_stubs=roots, branch_stubs=branches, tile_v=round(TILE_V, 3), tiles_u=TILES_U,
        verts_log=len(log.data.vertices), verts_wrap=len(wrap.data.vertices))
    os.makedirs(REF, exist_ok=True)
    with open(REF + "/fl_stats.json", "w") as f:
        json.dump(stats, f, indent=1)
    if EXPORT:
        bpy.ops.object.select_all(action="DESELECT")
        log.select_set(True); wrap.select_set(True); bpy.context.view_layer.objects.active = log
        bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                                 axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH"}, use_mesh_modifiers=True,
                                 mesh_smooth_type="FACE", use_tspace=True, colors_type="LINEAR", add_leaf_bones=False, path_mode="STRIP",
                                 embed_textures=False)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    print("RESULT " + json.dumps({k: v for k, v in stats.items() if k not in ("root_stubs", "branch_stubs")}))
    print("STUBS " + json.dumps(dict(roots=roots, branches=branches)))


if __name__ == "__main__":
    main()
