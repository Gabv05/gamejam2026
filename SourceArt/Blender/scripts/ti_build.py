# TEMPLE-INT-001: Small / Medium / Large temple interiors + exterior doorway, built from the
# contact sheets in SourceArt/References/TempleInteriors. Run inside Blender (MCP or headless):
#   exec(open(".../ti_build.py").read())  with  TI_ROOT = project root
# Units: metres, Z up, +Y = into the temple. Player at 1.3x: 2.43 m tall, ledge grab band 2.34-4.16 m
# above the feet, jump 1.95 m, wall run ~10.3 m, rope catch radius 1.56 m.
# Parts per temple (children of the root empty TI_<Size>):
#   _Struct  rendered + MeshCollider        _Visual  rendered, no collider (steps, spikes, pots, tiles)
#   _Col     collider only (stair ramps)    _Glow    doorway light cards (unlit in Unity)
# Markers (empties): SPAWN/SPAWN_Fwd, CHECK_n/CHECK_n_Fwd, EXIT (trigger box: scale = half extents),
#   EXIT_BACK (box), HAZARD_* (box), ROPE_n (rope anchor: rope hangs from here, placed later), LIGHT_n.
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix, Euler

ROOT = globals().get("TI_ROOT", "/Users/lewis/Documents/GameJam2026")
TEX = os.path.join(ROOT, "SourceArt/Textures/TempleInteriors")
MATS = ["Limestone", "RunWall", "Floor", "Trim", "Mossy", "Foundation", "Iron", "Terracotta", "RootBark", "DoorGlow"]
UVSCALE = {"Limestone": 3.0, "RunWall": 6.0, "Floor": 4.0, "Trim": 1.0, "Mossy": 3.0, "Foundation": 3.0,
           "Iron": 2.0, "Terracotta": 1.2, "RootBark": 2.0, "DoorGlow": 4.0}
random.seed(2026)

# ---------------------------------------------------------------- materials
def get_mat(name):
    m = bpy.data.materials.get("M_Temple" + name)
    if m: return m
    m = bpy.data.materials.new("M_Temple" + name); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    if name == "DoorGlow":
        bsdf.inputs["Base Color"].default_value = (1.0, 0.85, 0.6, 1)
        bsdf.inputs["Emission Color"].default_value = (1.0, 0.85, 0.6, 1)
        bsdf.inputs["Emission Strength"].default_value = 3.0
        return m
    bc = os.path.join(TEX, f"T_Temple{name}_BaseColor.png"); nm = os.path.join(TEX, f"T_Temple{name}_Normal.png")
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(bc, check_existing=True)
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = bpy.data.images.load(nm, check_existing=True)
    tn.image.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tn.outputs["Color"], nmap.inputs["Color"]); nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = 0.45 if name == "Iron" else 0.85
    bsdf.inputs["Metallic"].default_value = 0.6 if name == "Iron" else 0.0
    return m

# ---------------------------------------------------------------- geometry accumulator
PARTS = {}
CUR = {"t": None}
def acc(part):
    k = (CUR["t"], part)
    if k not in PARTS: PARTS[k] = {"v": [], "f": [], "m": [], "uv": [], "smooth": [], "bid": []}
    return PARTS[k]

def uv_for(co, n, mat, bounds):
    s = UVSCALE[mat]; ax = max(range(3), key=lambda i: abs(n[i]))
    if mat == "Trim" and ax != 2:
        z0, z1 = bounds[0][2], bounds[1][2]; h = max(z1 - z0, 0.05)
        along = co[1] if ax == 0 else co[0]
        return (along / (h * 4.0), (co[2] - z0) / h)
    if ax == 2: return (co[0] / s, co[1] / s)
    if ax == 0: return (co[1] / s, co[2] / s)
    return (co[0] / s, co[2] / s)

BOXES = []  # (temple, part, bid, min, max) of axis-aligned boxes: used to cull fully covered faces
BID = [0]
def add_bm(bm, mat, part="S", top_mat=None, smooth=False, aabb=None):
    a = acc(part); base = len(a["v"]); BID[0] += 1; bid = BID[0]
    if aabb: BOXES.append((CUR["t"], part, bid, aabb[0], aabb[1]))
    bmin = Vector((min(v.co.x for v in bm.verts), min(v.co.y for v in bm.verts), min(v.co.z for v in bm.verts)))
    bmax = Vector((max(v.co.x for v in bm.verts), max(v.co.y for v in bm.verts), max(v.co.z for v in bm.verts)))
    if bm.calc_volume(signed=True) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)  # never ship an inside-out part
    bm.normal_update()
    for v in bm.verts: a["v"].append(tuple(v.co))
    bm.verts.index_update()
    for f in bm.faces:
        m = top_mat if (top_mat and f.normal.z > 0.7) else mat
        a["f"].append([v.index + base for v in f.verts]); a["m"].append(m); a["smooth"].append(smooth); a["bid"].append(bid)
        a["uv"].append([uv_for(l.vert.co, f.normal, m, (bmin, bmax)) for l in f.loops])
    bm.free()

def box(x0, x1, y0, y1, z0, z1, mat="Limestone", part="S", bev=0.06, top=None, rot=None):
    if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4: return
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    sc = Vector((x1 - x0, y1 - y0, z1 - z0))
    for v in bm.verts: v.co = Vector((v.co.x * sc.x, v.co.y * sc.y, v.co.z * sc.z))
    b = min(bev, min(sc) * 0.3)
    if b > 0.005:
        try:
            bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=b, offset_type="OFFSET", segments=1,
                            profile=0.5, affect="EDGES", clamp_overlap=True)
        except Exception as e:
            print("bevel failed", e)
    if rot: bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=Euler(rot).to_matrix())
    bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)))
    add_bm(bm, mat, part, top, aabb=None if rot else ((x0, y0, z0), (x1, y1, z1)))

def boxc(cx, cy, cz, sx, sy, sz, mat, part="V", bev=0.04, rot=None):
    box(cx - sx / 2, cx + sx / 2, cy - sy / 2, cy + sy / 2, cz - sz / 2, cz + sz / 2, mat, part, bev, rot=rot)

def pyramid(cx, cy, z0, w, h, mat="Limestone", part="V"):
    bm = bmesh.new(); r = w / 2
    vs = [bm.verts.new((cx + dx * r, cy + dy * r, z0)) for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    ap = bm.verts.new((cx, cy, z0 + h))
    bm.faces.new(vs[::-1])
    for i in range(4): bm.faces.new((vs[i], vs[(i + 1) % 4], ap))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); add_bm(bm, mat, part)

def lathe(cx, cy, z0, prof, mat="Terracotta", part="V", seg=14, scale=1.0):
    bm = bmesh.new(); rings = []
    for r, z in prof:
        if r <= 1e-6: rings.append([bm.verts.new((cx, cy, z0 + z * scale))])
        else: rings.append([bm.verts.new((cx + math.cos(2 * math.pi * i / seg) * r * scale, cy + math.sin(2 * math.pi * i / seg) * r * scale, z0 + z * scale)) for i in range(seg)])
    for a, b in zip(rings, rings[1:]):
        for i in range(seg):
            j = (i + 1) % seg
            if len(a) == 1: bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1: bm.faces.new((a[i], a[j], b[0]))
            else: bm.faces.new((a[i], a[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); add_bm(bm, mat, part, smooth=True)

POT = [(0, 0), (0.30, 0), (0.42, 0.12), (0.50, 0.38), (0.44, 0.66), (0.28, 0.82), (0.22, 0.92), (0.29, 1.0), (0.25, 1.04), (0.17, 0.94), (0.15, 0.86), (0, 0.86)]
def pot(x, y, z, s=1.0):
    lathe(x, y, z, POT, scale=s)
    # carved band
    lathe(x, y, z + 0.40 * s, [(0, 0), (0.505, 0), (0.505, 0.14), (0, 0.14)], mat="Trim", scale=s)

def rubble(cx, cy, z, n=5, spread=1.2):
    for _ in range(n):
        s = random.uniform(0.25, 0.7)
        boxc(cx + random.uniform(-spread, spread), cy + random.uniform(-spread, spread), z + s * 0.35, s, s * random.uniform(0.6, 1.3), s * 0.7,
             "Mossy", "V", 0.05, rot=(random.uniform(-0.4, 0.4), random.uniform(-0.4, 0.4), random.uniform(0, 3.1)))

def stairs(x0, x1, y0, y1, zlo, zhi, part_ramp=True, mat="Mossy", stringers=True):
    """Flight along +Y from (y0, zlo) up to (y1, zhi). Visual steps + one collision ramp."""
    rise = zhi - zlo; n = max(1, int(round(abs(rise) / 0.3))); run = (y1 - y0) / n
    for i in range(n):
        box(x0, x1, y0 + i * run, y1 if i == n - 1 else y0 + (i + 1) * run + 0.02, zlo - 0.5 if i else zlo - 0.3, zlo + (i + 1) * rise / n, mat, "V", 0.04, top="Floor")
    if part_ramp:
        bm = bmesh.new()
        p = [(x0, y0, zlo), (x1, y0, zlo), (x1, y1, zhi), (x0, y1, zhi), (x0, y1, zlo - 0.5), (x1, y1, zlo - 0.5), (x1, y0, zlo - 0.5), (x0, y0, zlo - 0.5)]
        v = [bm.verts.new(c) for c in p]
        for f in ((0, 1, 2, 3), (7, 6, 1, 0), (3, 2, 5, 4), (0, 3, 4, 7), (1, 6, 5, 2), (4, 5, 6, 7)): bm.faces.new([v[i] for i in f])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); add_bm(bm, "Mossy", "C")
    # side stringers
    for xa, xb in (((x0 - 0.5, x0), (x1, x1 + 0.5)) if stringers else ()):
        box(xa, xb, y0, y1, zlo - 0.5, zhi + 0.3, "Mossy", "S", 0.05)

def stairs_down(x0, x1, y0, y1, zhi, zlo):
    """Flight along +Y descending from zhi at y0 to zlo at y1."""
    rise = zhi - zlo; n = max(1, int(round(rise / 0.3))); run = (y1 - y0) / n
    for i in range(n):
        box(x0, x1, y0 + i * run - (0.02 if i else 0), y0 + (i + 1) * run, zlo - 0.5, zhi - i * rise / n, "Mossy", "V", 0.04, top="Floor")
    bm = bmesh.new()
    p = [(x0, y0, zhi), (x1, y0, zhi), (x1, y1, zlo), (x0, y1, zlo), (x0, y1, zlo - 0.5), (x1, y1, zlo - 0.5), (x1, y0, zlo - 0.5), (x0, y0, zlo - 0.5)]
    v = [bm.verts.new(c) for c in p]
    for f in ((0, 1, 2, 3), (7, 6, 1, 0), (3, 2, 5, 4), (0, 3, 4, 7), (1, 6, 5, 2), (4, 5, 6, 7)): bm.faces.new([v[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); add_bm(bm, "Mossy", "C")

# ---------------------------------------------------------------- rects
def subtract(rect, holes):
    """Axis rect minus holes -> list of rects (grid decomposition, merged along x)."""
    x0, x1, y0, y1 = rect
    xs = sorted({x0, x1} | {min(max(h[i], x0), x1) for h in holes for i in (0, 1)})
    ys = sorted({y0, y1} | {min(max(h[i], y0), y1) for h in holes for i in (2, 3)})
    out = []
    for j in range(len(ys) - 1):
        run = None
        for i in range(len(xs) - 1):
            cx = (xs[i] + xs[i + 1]) / 2; cy = (ys[j] + ys[j + 1]) / 2
            inside = any(h[0] < cx < h[1] and h[2] < cy < h[3] for h in holes)
            if not inside:
                run = [run[0], xs[i + 1]] if run else [xs[i], xs[i + 1]]
            elif run: out.append((run[0], run[1], ys[j], ys[j + 1])); run = None
        if run: out.append((run[0], run[1], ys[j], ys[j + 1]))
    return out

def segments(a, b, gaps):
    cuts = sorted(gaps); out = []; p = a
    for g in cuts:
        if g[0] > p: out.append((p, g[0]))
        p = max(p, g[1])
    if p < b: out.append((p, b))
    return out

# ---------------------------------------------------------------- room
def room(x0, x1, y0, y1, fz, ceil, walls="SNWE", doors=(), sky=(), base=None, dress="SNWE", pil=5.0,
         floor=True, pits=(), wallmat="Limestone", runwall="", plinth=True, beams=4.0, frieze=True, floor_holes=(), pitwalls=True):
    """Interior rect x0..x1, y0..y1. Walls 1 m thick outside it. doors: (side, a, b, zb, zt) absolute.
    pits: (xa, xb, ya, yb, bottom_z). base: wall bottom z."""
    if base is None: base = min([fz - 1] + [p[4] - 1 for p in pits])
    ex0 = x0 - (1 if "W" in walls else 0); ex1 = x1 + (1 if "E" in walls else 0)
    ey0 = y0 - (1 if "S" in walls else 0); ey1 = y1 + (1 if "N" in walls else 0)
    dd = {s: [d for d in doors if d[0] == s] for s in "SNWE"}
    for s in walls:
        mat = "RunWall" if s in runwall else wallmat
        if s in "SN":
            yy = (y0 - 1, y0) if s == "S" else (y1, y1 + 1)
            gaps = [(d[1], d[2]) for d in dd[s]]
            for a, b in segments(ex0, ex1, gaps): box(a, b, yy[0], yy[1], base, ceil, mat)
            for d in dd[s]:
                box(d[1], d[2], yy[0], yy[1], d[4], ceil, mat); box(d[1], d[2], yy[0], yy[1], base, d[3], mat)
                doorframe(s, d, yy)
        else:
            xx = (x0 - 1, x0) if s == "W" else (x1, x1 + 1)
            gaps = [(d[1], d[2]) for d in dd[s]]
            for a, b in segments(y0, y1, gaps): box(xx[0], xx[1], a, b, base, ceil, mat)  # S/N walls own the corners
            for d in dd[s]:
                box(xx[0], xx[1], d[1], d[2], d[4], ceil, mat); box(xx[0], xx[1], d[1], d[2], base, d[3], mat)
                doorframe(s, d, xx)
    # ceiling with skylights
    for r in subtract((ex0, ex1, ey0, ey1), list(sky)):
        box(r[0], r[1], r[2], r[3], ceil, ceil + 1, "Foundation", "S", 0.04)
    for h in sky:
        hx0, hx1, hy0, hy1 = h
        box(hx0 - 0.5, hx0, hy0 - 0.5, hy1 + 0.5, ceil + 1, ceil + 3, "Mossy"); box(hx1, hx1 + 0.5, hy0 - 0.5, hy1 + 0.5, ceil + 1, ceil + 3, "Mossy")
        box(hx0, hx1, hy0 - 0.5, hy0, ceil + 1, ceil + 3, "Mossy"); box(hx0, hx1, hy1, hy1 + 0.5, ceil + 1, ceil + 3, "Mossy")
    if beams:
        n = int((y1 - y0) // beams)
        for i in range(1, n + 1):
            y = y0 + i * (y1 - y0) / (n + 1)
            box(x0, x1, y - 0.45, y + 0.45, ceil - 0.8, ceil, "Trim", "S", 0.05)
    if floor:
        for r in subtract((x0, x1, y0, y1), [p[:4] for p in pits] + list(floor_holes)):
            box(r[0], r[1], r[2], r[3], fz - 1, fz, "Floor", "S", 0.03)
    for p in pits:
        xa, xb, ya, yb, bz = p
        box(xa, xb, ya, yb, bz - 1, bz, "Foundation", "S", 0.03)
        if not pitwalls: continue
        if xa > x0 + 1e-3: box(xa - 1, xa, ya, yb, bz, fz - 1, "Foundation")
        if xb < x1 - 1e-3: box(xb, xb + 1, ya, yb, bz, fz - 1, "Foundation")
        if ya > y0 + 1e-3: box(xa, xb, ya - 1, ya, bz, fz - 1, "Foundation")
        if yb < y1 - 1e-3: box(xa, xb, yb, yb + 1, bz, fz - 1, "Foundation")
    # dressing on inner faces
    for s in dress:
        if s in runwall: continue
        dress_wall(s, x0, x1, y0, y1, fz, ceil, [d for d in doors if d[0] == s], pits, pil, plinth, frieze)

def doorframe(s, d, span):
    _, a, b, zb, zt = d
    t0, t1 = span
    for (lo, hi) in ((a - 0.7, a + 0.05), (b - 0.05, b + 0.7)):
        if s in "SN": box(lo, hi, t0 - 0.3, t1 + 0.3, zb, zt + 0.1, "Mossy", "S", 0.06)
        else: box(t0 - 0.3, t1 + 0.3, lo, hi, zb, zt + 0.1, "Mossy", "S", 0.06)
    if s in "SN": box(a - 0.9, b + 0.9, t0 - 0.35, t1 + 0.35, zt + 0.02, zt + 0.9, "Trim", "S", 0.06)
    else: box(t0 - 0.35, t1 + 0.35, a - 0.9, b + 0.9, zt + 0.02, zt + 0.9, "Trim", "S", 0.06)

def dress_wall(s, x0, x1, y0, y1, fz, ceil, doors, pits, pil, plinth, frieze):
    along = (x0, x1) if s in "SN" else (y0 + 0.21, y1 - 0.21)
    gaps = [(d[1] - 0.7, d[2] + 0.7) for d in doors]
    def B(a, b, d0, d1, z0, z1, mat, bev=0.05):  # a..b along wall, d0..d1 depth from inner face
        if s == "S": box(a, b, y0 + d0, y0 + d1, z0, z1, mat, "S", bev)
        elif s == "N": box(a, b, y1 - d1, y1 - d0, z0, z1, mat, "S", bev)
        elif s == "W": box(x0 + d0, x0 + d1, a, b, z0, z1, mat, "S", bev)
        else: box(x1 - d1, x1 - d0, a, b, z0, z1, mat, "S", bev)
    def over_pit(a, b):
        for p in pits:
            pa, pb = (p[0], p[1]) if s in "SN" else (p[2], p[3])
            edge_ok = (s == "W" and abs(p[0] - x0) < 1e-3) or (s == "E" and abs(p[1] - x1) < 1e-3) or (s == "S" and abs(p[2] - y0) < 1e-3) or (s == "N" and abs(p[3] - y1) < 1e-3)
            if edge_ok and pa < b and pb > a: return p
        return None
    segs = segments(along[0], along[1], gaps)
    fr0, fr1 = ceil - 2.3, ceil - 1.5
    for a, b in segs:
        if plinth:
            for pa, pb in segments(a, b, [((p[0], p[1]) if s in "SN" else (p[2], p[3])) for p in pits if over_pit(a, b) is p]):
                B(pa, pb, 0, 0.2, fz, fz + 0.5, "Foundation")
        L = b - a; n = int(L // pil)
        for i in range(1, n + 1):
            c = a + i * L / (n + 1)
            p = over_pit(c - 0.5, c + 0.5); zb = p[4] - 0.5 if p else fz - 0.5
            B(c - 0.5, c + 0.5, 0, 0.35, zb, fr0, "Mossy", 0.07)
    if frieze:
        fg = [(d[1] - 0.9, d[2] + 0.9) for d in doors if d[4] + 0.9 > fr0]
        for a, b in segments(along[0], along[1], fg): B(a, b, 0, 0.15, fr0, fr1, "Trim")

# ---------------------------------------------------------------- props
def dart_bay(s, x_or_y, a, fz):
    """Dart wall bay on an E/W wall: frame + 2x4 dark holes. a = start along Y."""
    x = x_or_y; sgn = -1 if s == "E" else 1
    d0 = x + sgn * 0.0; d1 = x + sgn * 0.25
    lo, hi = min(d0, d1), max(d0, d1)
    box(lo, hi, a, a + 4, fz + 0.5, fz + 3.6, "Limestone", "S", 0.05)
    for yy in (a - 0.4, a + 4): box(lo - 0.05, hi + 0.05, yy, yy + 0.4, fz - 0.3, fz + 3.6, "Mossy", "S", 0.05)
    box(lo - 0.08, hi + 0.08, a - 0.5, a + 4.5, fz + 3.6, fz + 4.0, "Mossy", "S", 0.05)
    hx = hi + 0.01 if s == "W" else lo - 0.02
    for r in range(2):
        for c in range(4):
            box(hx, hx + 0.02, a + 0.55 + c * 0.95, a + 0.95 + c * 0.95, fz + 1.6 + r * 1.0, fz + 2.0 + r * 1.0, "Iron", "V", 0.0)

def pressure_tile(cx, cy, fz):
    box(cx - 0.9, cx + 0.9, cy - 0.9, cy + 0.9, fz, fz + 0.03, "Trim", "V", 0.02)
    box(cx - 0.5, cx + 0.5, cy - 0.5, cy + 0.5, fz + 0.03, fz + 0.05, "Mossy", "V", 0.02)

def niche(s, x_or_y, a, fz, with_pot=True):
    """Wall niche frame on E/W wall (protruding frame with dark back, pot on sill)."""
    x = x_or_y; sgn = -1 if s == "E" else 1
    lo, hi = sorted((x, x + sgn * 0.5))
    box(lo, hi, a, a + 0.5, fz + 1.2, fz + 3.2, "Mossy"); box(lo, hi, a + 2.5, a + 3.0, fz + 1.2, fz + 3.2, "Mossy")
    box(lo, hi, a, a + 3.0, fz + 3.2, fz + 3.7, "Trim"); box(lo, hi, a, a + 3.0, fz + 0.5, fz + 1.2, "Mossy")
    bk = (x + sgn * 0.01, x + sgn * 0.03); box(min(bk), max(bk), a + 0.5, a + 2.5, fz + 1.2, fz + 3.2, "Foundation", "V", 0.0)
    if with_pot: pot((lo + hi) / 2 + sgn * 0.1, a + 1.5, fz + 1.2, 0.9)

def altar(cx, cy, z, w=3.0, d=1.6, h=1.1):
    box(cx - w / 2 - 0.25, cx + w / 2 + 0.25, cy - d / 2 - 0.25, cy + d / 2 + 0.25, z, z + 0.3, "Mossy")
    box(cx - w / 2, cx + w / 2, cy - d / 2, cy + d / 2, z + 0.3, z + h, "Limestone")
    box(cx - w / 2 + 0.4, cx + w / 2 - 0.4, cy - d / 2 - 0.05, cy + d / 2 + 0.05, z + 0.5, z + h - 0.25, "Trim", "S", 0.03)
    box(cx - w / 2 - 0.15, cx + w / 2 + 0.15, cy - d / 2 - 0.15, cy + d / 2 + 0.15, z + h, z + h + 0.25, "Mossy")

def vault_block(cx, cy, z, w=2.0, d=2.0, h=1.4):
    box(cx - w / 2, cx + w / 2, cy - d / 2, cy + d / 2, z, z + h, "Limestone", "S", 0.08, top="Mossy")
    box(cx - w / 2 - 0.03, cx + w / 2 + 0.03, cy - d / 2 + 0.3, cy + d / 2 - 0.3, z + 0.35, z + h - 0.35, "Trim", "V", 0.03)

def spike_bed(x0, x1, y0, y1, z):
    box(x0, x1, y0, y1, z, z + 0.3, "Mossy", "S", 0.04)
    nx = max(1, int((x1 - x0) / 1.0)); ny = max(1, int((y1 - y0) / 1.0))
    for i in range(nx):
        for j in range(ny):
            pyramid(x0 + (i + 0.5) * (x1 - x0) / nx, y0 + (j + 0.5) * (y1 - y0) / ny, z + 0.3, 0.7, 1.0)

def rope_beam(x0, x1, y, z, ring_x=0.0):
    """Stone beam (bottom at z) spanning X with a carved block + iron ring at ring_x. Returns anchor."""
    box(x0, x1, y - 0.6, y + 0.6, z, z + 1.2, "Trim", "S", 0.06)
    box(ring_x - 0.7, ring_x + 0.7, y - 0.75, y + 0.75, z - 0.6, z + 0.2, "Mossy", "S", 0.06)
    r = 0.38; t = 0.08
    box(ring_x - r, ring_x + r, y - t, y + t, z - 0.6 - t, z - 0.6 + t, "Iron", "V", 0.02)
    box(ring_x - r, ring_x + r, y - t, y + t, z - 0.6 - 2 * r - t, z - 0.6 - 2 * r + t, "Iron", "V", 0.02)
    box(ring_x - r - t, ring_x - r + t, y - t * 0.8, y + t * 0.8, z - 0.6 - 2 * r + t, z - 0.6 - t, "Iron", "V", 0.02)
    box(ring_x + r - t, ring_x + r + t, y - t * 0.8, y + t * 0.8, z - 0.6 - 2 * r + t, z - 0.6 - t, "Iron", "V", 0.02)
    return (ring_x, y, z - 0.6 - 2 * r)

def glow_card(s, d, span, inset=0.0):
    """Bright card filling the doorway flush with the room-side wall face (part G), so nothing beyond the opening can be seen.
    1 cm inside the opening and 5 cm oversized on every edge: the edges are buried in the jambs, lintel and floor (no crack, no
    coplanar faces with the wall)."""
    _, a, b, zb, zt = d
    if s == "S": y1 = span[1] - 0.01 - inset; box(a - 0.05, b + 0.05, y1 - 0.02, y1, zb - 0.05, zt + 0.05, "DoorGlow", "G", 0.0)
    elif s == "N": y0 = span[0] + 0.01 + inset; box(a - 0.05, b + 0.05, y0, y0 + 0.02, zb - 0.05, zt + 0.05, "DoorGlow", "G", 0.0)

def gate_panel(cx, y, zb, w=4.0, h=5.0):
    """Shrine gate relief on a N wall inner face at y (faces -Y)."""
    box(cx - w / 2, cx + w / 2, y - 0.3, y, zb, zb + h, "Limestone", "S", 0.05)
    box(cx - 0.8, cx + 0.8, y - 0.4, y - 0.3, zb + 1.7, zb + 3.3, "Trim", "S", 0.03)
    box(cx - 1.6, cx + 1.6, y - 0.36, y - 0.3, zb + 2.35, zb + 2.65, "Trim", "S", 0.02)
    box(cx - 0.15, cx + 0.15, y - 0.34, y - 0.3, zb + 0.3, zb + h - 0.3, "Foundation", "V", 0.0)

# ---------------------------------------------------------------- markers
MARK = []
def mark(name, co, size=None, fwd=None):
    MARK.append((CUR["t"], name, co, size))
    if fwd is not None: MARK.append((CUR["t"], name + "_Fwd", (co[0] + fwd[0], co[1] + fwd[1], co[2]), None))

def trig(name, x0, x1, y0, y1, z0, z1):
    mark(name, ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), ((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2))

# ================================================================ SMALL TEMPLE
def build_small():
    CUR["t"] = "Small"
    # Entry hall with landing + stairs down; side alcove door on E
    room(-4, 4, -12, 16, 0, 9, walls="SNWE",
         doors=[("S", -2, 2, 3, 7.5), ("N", -2, 2, 0, 4.5), ("E", 4, 8, 0, 4.5)],
         sky=[(-1.5, 1.5, 9, 12)], pil=5.0, dress="WE", plinth=True, floor_holes=[(-4, 4, -12, -6)])
    box(-4, 4, -12, -6, -1, 3, "Foundation", "S", 0.04, top="Floor")                  # landing (z 3)
    stairs_down(-4.3, 4.3, -6, 0, 3, 0)
    d = ("S", -2, 2, 3, 7.5); glow_card("S", d, (-13, -12))
    trig("EXIT_BACK", -2, 2, -13.4, -11.6, 3, 6)
    mark("SPAWN", (0, -9.5, 3.0), fwd=(0, 1))
    niche("W", -4, 2.85, 0); niche("W", -4, 7.5, 0); niche("E", 4, 8.8, 0, with_pot=False)
    pot(-2.8, 14.5, 0, 0.8); rubble(2.8, 14, 0, 6, 0.8); rubble(-3, 1.5, 0, 4, 0.6)
    # Side alcove (x 5..14)
    room(5, 14, 1, 11, 0, 7, walls="SNE", doors=[], sky=[], dress="SNE", pil=4.5)
    altar(10.5, 6, 0, 2.4, 1.6, 1.2); pot(10.5, 6, 1.45, 0.75)
    pot(6.3, 9.6, 0, 1.2); pot(7.6, 10.1, 0, 0.8); pot(12.6, 2.4, 0, 0.9)
    rubble(13, 9.5, 0, 7, 0.9); boxc(12.9, 8.6, 1.2, 0.9, 2.2, 0.8, "Limestone", "V", 0.06, rot=(0.3, 0.6, 0.2))
    mark("LIGHT_1", (0, 4, 7)); mark("LIGHT_2", (9.5, 6, 5.5))
    # Dart hall (y 17..32)
    room(-4, 4, 17, 32, 0, 7, walls="NWE", doors=[("N", -2, 2, 0, 4.5)], dress="", beams=3.5)
    dart_bay("W", -4, 19.5, 0); dart_bay("E", 4, 19.5, 0); dart_bay("W", -4, 25.5, 0); dart_bay("E", 4, 25.5, 0)
    pressure_tile(-1.6, 22, 0); pressure_tile(1.6, 22, 0); pressure_tile(0, 29.5, 0)
    vault_block(0, 26.5, 0, 4.0, 1.6, 1.3)
    mark("LIGHT_3", (0, 24.5, 5.5))
    # Parkour gap (y 33..49): pit y 36..46, two stepping blocks
    room(-4, 4, 33, 49, 0, 8, walls="NWE", doors=[("N", -2, 2, 0, 4.5)], pits=[(-4, 4, 36, 46, -5)],
         sky=[(-1.5, 1.5, 39, 43)], dress="WE", pil=4.0, plinth=True)
    box(-1.5, 1.5, 37.5, 40, -5, 0.4, "Limestone", "S", 0.08, top="Mossy")
    box(-1.5, 1.5, 41.5, 44, -5, 1.0, "Limestone", "S", 0.08, top="Mossy")
    trig("HAZARD_Pit", -4, 4, 36, 46, -5, -1.5)
    mark("CHECK_1", (0, 34.6, 0), fwd=(0, 1))
    mark("LIGHT_4", (0, 41, 6))
    # Shrine room (y 50..64): steps, altar, gate = exit
    room(-4, 4, 50, 64, 0, 9, walls="NWE", sky=[(-1.5, 1.5, 56, 60)], dress="WE", pil=4.5, floor_holes=[(-4, 4, 57.4, 64)])
    stairs(-4, 4, 55, 57.4, 0, 0.9, stringers=False)
    box(-4, 4, 57.4, 64, -1, 0.9, "Mossy", "S", 0.04, top="Floor")
    altar(0, 59.3, 0.9, 2.6, 1.3, 1.1)
    gate_panel(0, 64, 0.9, 4.0, 5.0)
    trig("EXIT", -2.2, 2.2, 61.6, 63.7, 0.9, 3.6)
    mark("CHECK_2", (0, 51.5, 0), fwd=(0, 1))
    mark("LIGHT_5", (0, 58, 7))

# ================================================================ MEDIUM TEMPLE
def build_medium():
    CUR["t"] = "Medium"
    # Entry hall (x -7..7, y -2..16) with four piers and a skylight
    room(-7, 7, -2, 16, 0, 10, walls="SNWE", doors=[("S", -2, 2, 0, 5), ("N", -2.5, 2.5, 0, 5)],
         sky=[(-2, 2, 5, 10)], dress="WE", pil=4.5)
    d = ("S", -2, 2, 0, 5); glow_card("S", d, (-3, -2))
    trig("EXIT_BACK", -2, 2, -3.4, -1.6, 0, 3)
    mark("SPAWN", (0, 0.6, 0), fwd=(0, 1))
    for px in (-4.2, 4.2):
        for py in (4.0, 11.5):
            box(px - 1.1, px + 1.1, py - 1.1, py + 1.1, 0, 0.6, "Mossy")
            box(px - 0.9, px + 0.9, py - 0.9, py + 0.9, 0.6, 7.6, "Limestone", "S", 0.08)
            box(px - 0.95, px + 0.95, py - 0.95, py + 0.95, 5.6, 6.6, "Trim", "S", 0.05)
            box(px - 1.15, px + 1.15, py - 1.15, py + 1.15, 7.6, 8.4, "Mossy")
            box(px - 1.25, px + 1.25, py - 1.25, py + 1.25, 8.4, 10.5, "Mossy")
    pot(-6, 14.6, 0, 1.1); pot(-5.1, 15, 0, 0.7); rubble(6, 0.5, 0, 5, 0.7)
    mark("LIGHT_1", (0, 7.5, 8))
    # Wall-run corridor (x -4..4, y 17..41): spike pit y 21..30, smooth run wall on E
    room(-4, 4, 17, 41, 0, 10, walls="WE", runwall="E", pits=[(-4, 4, 21, 30, -3)],
         sky=[(-1.5, 1.5, 24, 27)], dress="W", pil=5.0, beams=5.0)
    spike_bed(-4, 4, 21, 30, -3)
    trig("HAZARD_Spikes", -4, 4, 21, 30, -3, -1.2)
    mark("CHECK_1", (0, 18.6, 0), fwd=(0, 1))
    mark("LIGHT_2", (0, 25.5, 8))
    # Rope hall (x -8..8, y 42..70): chasm y 46..58 crossed by a rope from the beam (rope placed later)
    room(-8, 8, 42, 70, 0, 16, walls="SNWE", doors=[("S", -2.5, 2.5, 0, 5), ("N", -2, 2, 0, 5)],
         pits=[(-8, 8, 46, 58, -12)], sky=[(-2, 2, 49, 55)], dress="WE", pil=5.0, beams=0)
    a = rope_beam(-8.3, 8.3, 52.0, 14.0)
    mark("ROPE_1", a)
    trig("HAZARD_Chasm", -8, 8, 46, 58, -12, -4)
    mark("CHECK_2", (0, 44.0, 0), fwd=(0, 1))
    d = ("N", -2, 2, 0, 5); glow_card("N", d, (70, 71))
    trig("EXIT", -2, 2, 69.6, 71.4, 0, 3)
    pot(6.5, 68.5, 0, 1.0); pot(-6.6, 68.8, 0, 0.8); rubble(-6, 60, 0, 6, 1.0)
    mark("LIGHT_3", (0, 52, 10)); mark("LIGHT_4", (0, 64, 6))

# ================================================================ LARGE TEMPLE
def build_large():
    CUR["t"] = "Large"
    # Processional hall (x -14..14, y -2..44), courts at -2.5, raised causeway at 0, stepped dais
    room(-14, 14, -2, 44, -2.5, 22, walls="SNWE", doors=[("S", -2, 2, 0, 5), ("N", -2.5, 2.5, 7.5, 12.5)],
         sky=[(-9, -4, 8, 14), (4, 9, 8, 14), (-9, -4, 22, 28), (4, 9, 22, 28)], dress="WE", pil=4.0, beams=6.0)
    box(-3, 3, -2, 26, -2.5, 0, "Foundation", "S", 0.05, top="Floor")                 # causeway
    d = ("S", -2, 2, 0, 5); glow_card("S", d, (-3, -2))
    trig("EXIT_BACK", -2, 2, -3.4, -1.6, 0, 3)
    mark("SPAWN", (0, 1.0, 0), fwd=(0, 1))
    for y in (6, 14, 20):
        for x in (-2.2, 2.2): vault_block(x, y, 0, 1.4, 1.6, 1.4)
    # dais tiers
    for sx in (-1, 1):                                                                # tiers, split by the stair
        lo, hi = (-14.3, -3.5) if sx < 0 else (3.5, 14.3); box(lo, hi, 30, 44, -2.5, 2.5, "Limestone", "S", 0.06, top="Mossy")
        lo, hi = (-9, -3.5) if sx < 0 else (3.5, 9); box(lo, hi, 34, 44, 2.5, 5.0, "Limestone", "S", 0.06, top="Mossy")
        lo, hi = (-4, -3.5) if sx < 0 else (3.5, 4); box(lo, hi, 38, 44, 5.0, 7.5, "Limestone", "S", 0.06, top="Mossy")
        for z, x0, x1, y in ((0.0, -14, -3.5, 30), (2.5, -9, -3.5, 34), (5.0, -4, -3.5, 38)):
            a0, a1 = (x0, x1) if sx < 0 else (-x1, -x0); box(a0, a1, y - 0.15, y, z + 1.0, z + 1.8, "Trim", "S", 0.03)
    box(-3, 3, 38, 44, -2.5, 7.5, "Limestone", "S", 0.06, top="Floor")                # top landing
    stairs(-3, 3, 26, 38, 0, 7.5)
    for sx in (-1, 1):                                                                # twin flanking stairs
        stairs(min(sx * 8, sx * 11), max(sx * 8, sx * 11), 22, 30, -2.5, 2.5)
    # dais shrines (decor masses)
    for sx in (-1, 1):
        box(sx * 11.5 - 1.8, sx * 11.5 + 1.8, 38, 43, 2.5, 6.5, "Limestone", "S", 0.06, top="Mossy")
        box(sx * 11.5 - 2.1, sx * 11.5 + 2.1, 37.7, 43.3, 6.5, 7.2, "Trim", "S", 0.05)
        box(sx * 11.5 - 0.7, sx * 11.5 + 0.7, 37.95, 38.0, 3.0, 5.2, "Foundation", "V", 0.0)
    pot(-12.8, 31.5, 2.5, 1.1); pot(12.6, 31.2, 2.5, 0.9); rubble(-11, 4, -2.5, 8, 1.5); rubble(10, 16, -2.5, 6, 1.2)
    mark("LIGHT_1", (0, 10, 16)); mark("LIGHT_2", (0, 32, 14))
    # Ledge shimmy hall (x -8..8, y 45..69): terraces at 7.5, pit to -10, ledge on W wall top 10.4
    room(-8, 8, 45, 69, 7.5, 22, walls="WE", pits=[(-8, 8, 49, 61, -10)], dress="E", pil=4.0, beams=6.0,
         floor=False, base=-11, pitwalls=False)
    box(-8, 8, 45, 49, -11, 7.5, "Foundation", "S", 0.05, top="Floor")
    box(-8, 8, 61, 69, -11, 7.5, "Foundation", "S", 0.05, top="Floor")
    box(-7.98, 7.98, 49, 49.15, 6.2, 7.2, "Trim", "S", 0.02); box(-7.98, 7.98, 60.85, 61, 6.2, 7.2, "Trim", "S", 0.02)
    box(-8, -7.45, 47.5, 62.5, 10.0, 10.4, "Mossy", "S", 0.04)                          # grab ledge
    box(-8, -7.6, 47.5, 62.5, 9.6, 10.0, "Trim", "S", 0.02)                             # carved under-band
    box(-8, -7.7, 47.5, 62.5, 13.6, 14.2, "Trim", "S", 0.02)                             # frieze above (out of reach)
    trig("HAZARD_Shimmy", -8, 8, 49, 61, -10, 3)
    mark("CHECK_1", (-5.5, 47.0, 7.5), fwd=(0, 1))
    mark("LIGHT_3", (0, 55, 17))
    # Rope gallery (x -12..12, y 70..106): pillar platform, two rope beams (ropes placed later)
    room(-12, 12, 70, 106, 7.5, 26, walls="SNWE", doors=[("S", -2.5, 2.5, 7.5, 12.5), ("N", -2, 2, 7.5, 12.5)],
         pits=[(-12, 12, 74, 98, -10)], sky=[(-3, 3, 76, 80), (-3, 3, 92, 96)], dress="WE", pil=4.0, beams=0,
         floor=True, plinth=False)
    box(-4, 4, 82, 90, -10, 7.5, "Limestone", "S", 0.08, top="Floor")                   # pillar platform
    box(-4.2, 4.2, 81.8, 90.2, 5.5, 6.6, "Trim", "S", 0.04)
    box(-11.98, 11.98, 74, 74.15, 6.2, 7.2, "Trim", "S", 0.02); box(-11.98, 11.98, 97.85, 98, 6.2, 7.2, "Trim", "S", 0.02)
    a1 = rope_beam(-12.3, 12.3, 78.0, 23.0); a2 = rope_beam(-12.3, 12.3, 94.0, 23.0)
    mark("ROPE_1", a1); mark("ROPE_2", a2)
    trig("HAZARD_Gallery", -12, 12, 74, 98, -10, 3)
    mark("CHECK_2", (0, 72.0, 7.5), fwd=(0, 1)); mark("CHECK_3", (0, 86.0, 7.5), fwd=(0, 1))
    d = ("N", -2, 2, 7.5, 12.5); glow_card("N", d, (106, 107))
    trig("EXIT", -2, 2, 105.6, 107.4, 7.5, 10.5)
    pot(10.5, 104.5, 7.5, 1.1); pot(-10.6, 104.2, 7.5, 0.9); rubble(-9, 71.5, 7.5, 5, 0.8)
    mark("LIGHT_4", (0, 86, 18)); mark("LIGHT_5", (0, 102, 12))

# ================================================================ EXTERIOR DOORWAY (placed on the map temples)
def build_doorway():
    CUR["t"] = "Doorway"
    # Origin = ground at the centre of the front face; opening faces -Y (toward the player)
    box(-3.6, 3.6, -1.6, 0.2, -0.4, 0.0, "Mossy")                                      # threshold step
    for x0, x1 in ((-3.5, -2.0), (2.0, 3.5)):
        box(x0, x1, -1.2, 0.0, 0, 5.2, "Limestone", "S", 0.08)
        box(x0 - 0.15, x1 + 0.15, -1.35, 0.15, 0, 0.6, "Mossy")
    box(-3.9, 3.9, -1.4, 0.2, 5.2, 6.4, "Trim", "S", 0.08)
    box(-3.6, 3.6, -1.2, 0.0, 6.4, 7.0, "Mossy")
    box(-2.0, 2.0, 0.0, 0.1, 0, 5.2, "Foundation", "S", 0.0)                           # back plate
    box(-2.0, 2.0, -0.05, 0.0, 0, 5.2, "DoorGlow", "G", 0.0)
    trig("ENTER", -2.0, 2.0, -1.4, 0.2, 0, 3.0)
    mark("RETURN", (0, -4.0, 0), fwd=(0, -1))

def cull_covered(t, part, a, eps=0.012):
    """Delete faces whose whole area sits against the inside of another solid box (never visible, and the
    source of hidden coplanar z-fighting). Struct faces are only culled by Struct boxes so the collider
    keeps every surface it needs; Visual faces may be culled by any box."""
    boxes = [b for b in BOXES if b[0] == t and (b[1] == "S" or part == "V")]
    keep = []
    for fi, f in enumerate(a["f"]):
        co = [Vector(a["v"][i]) for i in f]
        c = sum(co, Vector()) / len(co)
        n = (co[1] - co[0]).cross(co[2] - co[1])
        if n.length < 1e-9: keep.append(fi); continue
        n.normalize()
        pts = [p + (c - p) * 0.02 + n * eps for p in co] + [c + n * eps]
        lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        own = a["bid"][fi]; covered = False
        for (_, _, bid, bmin, bmax) in boxes:
            if bid == own: continue
            if bmin[0] - 1e-4 <= lo.x and hi.x <= bmax[0] + 1e-4 and bmin[1] - 1e-4 <= lo.y and hi.y <= bmax[1] + 1e-4 and bmin[2] - 1e-4 <= lo.z and hi.z <= bmax[2] + 1e-4:
                covered = True; break
        if not covered: keep.append(fi)
    CULLED[(t, part)] = len(a["f"]) - len(keep)
    for k in ("f", "m", "uv", "smooth", "bid"): a[k] = [a[k][i] for i in keep]
CULLED = {}

# ================================================================ assemble
def finalize():
    out = {}
    for t in ["Small", "Medium", "Large", "Doorway"]:
        rootname = "TI_" + t if t != "Doorway" else "SM_TempleDoorway"
        root = bpy.data.objects.get(rootname) or bpy.data.objects.new(rootname, None)
        if root.name not in bpy.context.scene.collection.objects: bpy.context.scene.collection.objects.link(root)
        root.empty_display_type = "ARROWS"
        counts = {}
        for (tt, part), a in PARTS.items():
            if tt != t: continue
            if part in "SV": cull_covered(t, part, a)
            nm = rootname + "_" + {"S": "Struct", "V": "Visual", "C": "Col", "G": "Glow"}[part]
            usedv = sorted({i for f in a["f"] for i in f}); rm = {o: n for n, o in enumerate(usedv)}
            me = bpy.data.meshes.new(nm); me.from_pydata([a["v"][i] for i in usedv], [], [[rm[i] for i in f] for f in a["f"]])
            used = sorted(set(a["m"]), key=MATS.index)
            for mn in used: me.materials.append(get_mat(mn))
            me.polygons.foreach_set("material_index", [used.index(m) for m in a["m"]])
            me.polygons.foreach_set("use_smooth", a["smooth"])
            uvl = me.uv_layers.new(name="UVMap")
            flat = [c for f in a["uv"] for uv in f for c in uv]
            uvl.data.foreach_set("uv", flat)
            me.validate(); me.update()
            ob = bpy.data.objects.new(nm, me); bpy.context.scene.collection.objects.link(ob); ob.parent = root
            counts[nm] = {"tris": sum(len(p.vertices) - 2 for p in me.polygons), "verts": len(me.vertices), "mats": used}
        for (tt, name, co, size) in MARK:
            if tt != t: continue
            e = bpy.data.objects.new(f"{t}_{name}", None); bpy.context.scene.collection.objects.link(e); e.parent = root; e["ti_marker"] = 1
            e.location = co
            if size: e.empty_display_type = "CUBE"; e.scale = size
            else: e.empty_display_type = "SINGLE_ARROW" if name.endswith("_Fwd") else "PLAIN_AXES"; e.empty_display_size = 0.5
        out[rootname] = counts
    return out

for o in list(bpy.data.objects):
    if o.name.startswith(("TI_Small", "TI_Medium", "TI_Large", "SM_TempleDoorway")) or (o.type == "EMPTY" and o.get("ti_marker")):
        bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    if m.users == 0: bpy.data.meshes.remove(m)
PARTS.clear(); MARK.clear(); BOXES.clear(); BID[0] = 0; CULLED.clear()
build_small(); build_medium(); build_large(); build_doorway()
RESULT = finalize()
# lay the temples side by side for viewing (export resets roots to the origin)
for name, x in (("TI_Small", 0), ("TI_Medium", 60), ("TI_Large", 130), ("SM_TempleDoorway", -40)):
    bpy.data.objects[name].location = (x, 0, 0)
print(RESULT)
