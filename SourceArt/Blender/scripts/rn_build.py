# JAM-084 rune props: SM_AbilityShrine + SM_GolemSummonCircle (geometry, UVs, material slots).
# Run headless (never in someone's live session):
#   Blender -b --factory-startup --python-exit-code 1 -P rn_build.py
# Units metres, Blender Z up, pivot = ground centre (0,0,0). Front = Blender -Y (= Unity +Z after the
# house FBX export: axis_forward -Z, axis_up Y, bake_space_transform).
# Slot 0 = stone material, slot 1 = glow material (emissive; Unity dims it).
# Shrine sizes follow the placeholder AbilityShrine.prefab (base 1.6 m, pillar 0.9 m, gem top 2.15 m).
# Circle follows GolemSummonPoint.prefab (rune ring 7 m, interaction radius 3.5 m).
import bpy, bmesh, math, os, sys, json, random
from mathutils import Vector, Matrix, Euler

ROOT = "/Users/lewis/Documents/GameJam2026"
SK = ROOT + "/.claude/skills"
sys.path.append(SK + "/scenario-blender-uv-baking/scripts"); sys.path.append(SK + "/scenario-blender-expert/scripts")
import bx_uvbake as ub
BLEND = ROOT + "/SourceArt/Blender/Runes.blend"
INFO = ROOT + "/SourceArt/References/Runes/rn_build.json"
random.seed(84)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.unit_settings.system = "METRIC"; sc.unit_settings.scale_length = 1.0

def mat(name, col):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = col
    return m

MATS = {"shrine": [mat("M_RuneShrine_Stone", (0.67, 0.58, 0.45, 1)), mat("M_RuneShrine_Glow", (1.0, 0.7, 0.25, 1))],
        "circle": [mat("M_RuneCircle_Stone", (0.5, 0.5, 0.45, 1)), mat("M_RuneCircle_Glow", (1.0, 0.7, 0.25, 1))]}

# ------------------------------------------------------------------ helpers
def tbox(bm, cx, cy, z0, z1, w0, d0, w1=None, d1=None, bev=0.03, del_bottom=True, del_top=False, mi=0):
    """Tapered box (w0 x d0 at z0 -> w1 x d1 at z1), chamfered edges. Returns its faces."""
    w1 = w0 if w1 is None else w1; d1 = d0 if d1 is None else d1
    tmp = bmesh.new(); bmesh.ops.create_cube(tmp, size=1.0)
    for v in tmp.verts:
        top = v.co.z > 0
        w, d = (w1, d1) if top else (w0, d0)
        v.co = Vector((cx + v.co.x * w, cy + v.co.y * d, z1 if top else z0))
    if bev > 0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bev, offset_type="OFFSET", segments=1, profile=0.5,
                        affect="EDGES", clamp_overlap=True)
    tmp.normal_update()
    kill = []
    for f in tmp.faces:
        if del_bottom and f.normal.z < -0.99: kill.append(f)
        if del_top and f.normal.z > 0.99: kill.append(f)
    bmesh.ops.delete(tmp, geom=kill, context="FACES")
    for f in tmp.faces: f.material_index = mi
    me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free()
    n0 = len(bm.faces); bm.from_mesh(me); bpy.data.meshes.remove(me)
    bm.faces.ensure_lookup_table()
    return [bm.faces[i] for i in range(n0, len(bm.faces))]

def bipyramid(bm, base, axis_rot, r0, r1, h0, h1, h2, h3, seg=6, rot=0.0, mi=1):
    """Crystal: tip at h0, ring r0 at h1, ring r1 at h2, tip at h3 (along local Z), rotated by axis_rot."""
    M = Matrix.Translation(base) @ axis_rot.to_matrix().to_4x4()
    def P(x, y, z): return bm.verts.new(M @ Vector((x, y, z)))
    b = P(0, 0, h0); t = P(0, 0, h3)
    ra = [P(math.cos(rot + 2 * math.pi * i / seg) * r0, math.sin(rot + 2 * math.pi * i / seg) * r0, h1) for i in range(seg)]
    rb = [P(math.cos(rot + 2 * math.pi * i / seg) * r1, math.sin(rot + 2 * math.pi * i / seg) * r1, h2) for i in range(seg)]
    fs = []
    for i in range(seg):
        j = (i + 1) % seg
        fs += [bm.faces.new((b, ra[j], ra[i])), bm.faces.new((ra[i], ra[j], rb[j], rb[i])), bm.faces.new((rb[i], rb[j], t))]
    for f in fs: f.material_index = mi
    return fs

def new_obj(name, bm, mats):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    return o

def finish(o, recalc=True):
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    if recalc: bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context="EDGES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(o.data); bm.free()
    for p in o.data.polygons: p.use_smooth = False

# ------------------------------------------------------------------ shrine
def build_shrine():
    bm = bmesh.new()
    tbox(bm, 0, 0, -0.05, 0.16, 1.60, 1.60, bev=0.035)            # plinth step 1 (5 cm skirt below ground)
    tbox(bm, 0, 0, 0.13, 0.30, 1.26, 1.26, bev=0.03)              # plinth step 2
    pil = tbox(bm, 0, 0, 0.27, 1.12, 0.84, 0.84, 0.76, 0.76, bev=0.025, del_top=True)   # tapered pillar
    tbox(bm, 0, 0, 1.08, 1.20, 0.92, 0.92, bev=0.025, del_bottom=False)   # cornice
    tbox(bm, 0, 0, 1.18, 1.34, 1.06, 1.06, bev=0.035, del_bottom=False)   # top slab
    tbox(bm, 0, 0, 1.31, 1.44, 0.58, 0.58, bev=0.03)                      # crystal cradle
    for sx, sy in ((1, 1), (1, -1), (-1, 1), (-1, -1)):                    # corner caps on step 2 (temple cornice blocks)
        tbox(bm, sx * 0.52, sy * 0.52, 0.27, 0.40, 0.20, 0.20, bev=0.025)
    # rune panels: inset the four pillar sides
    bm.normal_update()
    sides = [f for f in pil if f.is_valid and abs(f.normal.z) < 0.3 and f.calc_area() > 0.4]
    res = bmesh.ops.inset_individual(bm, faces=sides, thickness=0.13, depth=-0.022, use_even_offset=True)
    for f in sides: f.material_index = 1
    # crystals
    bipyramid(bm, Vector((0, 0, 0)), Euler((0, 0, 0)), 0.19, 0.165, 1.36, 1.60, 1.90, 2.14, rot=0.26)
    bipyramid(bm, Vector((0.15, 0.06, 1.38)), Euler((0, math.radians(26), math.radians(10))), 0.07, 0.06, 0.0, 0.1, 0.26, 0.37, rot=0.5)
    bipyramid(bm, Vector((-0.13, -0.10, 1.38)), Euler((math.radians(18), math.radians(-20), 0)), 0.06, 0.05, 0.0, 0.09, 0.2, 0.30, rot=0.1)
    o = new_obj("SM_AbilityShrine", bm, MATS["shrine"]); finish(o)
    return o, {"panels": len(sides)}

# ------------------------------------------------------------------ circle
N = 72                       # angular segments (5 deg); segment k is centred on k*5 deg
RINGS = [0.3, 0.9, 1.5, 2.1, 2.55, 2.85, 3.15]
TOP, RECESS = 0.15, 0.025
SPOKES = [k for k in range(N) if k % 12 == 0]      # 0, 60, ... deg: one per standing stone
STONE_R = 3.02

def is_recess(x, y):
    r = math.hypot(x, y)
    if r < 0.9 or 2.55 < r < 2.85: return True
    if 0.9 <= r <= 2.55:
        k = int(math.floor((math.degrees(math.atan2(y, x)) + 2.5) / 5.0)) % N
        return k in SPOKES
    return False

def build_dais():
    bm = bmesh.new()
    off = -math.pi / N
    def ring(r, z): return [bm.verts.new((r * math.cos(off + 2 * math.pi * k / N), r * math.sin(off + 2 * math.pi * k / N), z)) for k in range(N)]
    c = bm.verts.new((0, 0, TOP))
    rings = [ring(r, TOP) for r in RINGS]
    rec = []
    fan = [bm.faces.new((c, rings[0][k], rings[0][(k + 1) % N])) for k in range(N)]
    rec += fan
    for i in range(len(RINGS) - 1):
        for k in range(N):
            j = (k + 1) % N
            f = bm.faces.new((rings[i][k], rings[i + 1][k], rings[i + 1][j], rings[i][j]))
            r0 = RINGS[i]
            if r0 < 0.9 - 1e-6 or abs(r0 - 2.55) < 1e-6 or (0.9 - 1e-6 < r0 < 2.55 - 1e-6 and k in SPOKES):
                rec.append(f)
    # outer chamfer and skirt
    ch = ring(3.30, 0.04); sk = ring(3.30, -0.08)
    for k in range(N):
        j = (k + 1) % N
        bm.faces.new((rings[-1][k], ch[k], ch[j], rings[-1][j]))
        bm.faces.new((ch[k], sk[k], sk[j], ch[j]))
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    ex = bmesh.ops.extrude_face_region(bm, geom=rec)
    left = [f for f in rec if f.is_valid]
    if left: bmesh.ops.delete(bm, geom=left, context="FACES_ONLY")
    nv = [g for g in ex["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=nv, vec=(0, 0, -RECESS))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.normal_update()
    for f in bm.faces:                     # explicit orientation: floors up, walls into the recess, rim outward
        n, c = f.normal, f.calc_center_median()
        if abs(n.z) > 0.5:
            if n.z < 0: f.normal_flip()
        else:
            r = Vector((c.x, c.y)).length
            if r > 3.2:
                want = Vector((c.x, c.y, 0)).normalized()
            else:
                p = c + Vector((n.x, n.y, 0)) * 0.004
                want_in = is_recess(p.x, p.y)
                if not want_in: f.normal_flip()
                continue
            if n.dot(want) < 0: f.normal_flip()
    bm.normal_update()
    for f in bm.faces: f.material_index = 1 if (f.normal.z > 0.99 and f.calc_center_median().z < TOP - 0.01) else 0
    o = new_obj("Dais", bm, MATS["circle"]); finish(o, recalc=False)
    return o

def build_stones():
    bm = bmesh.new(); boxes = []
    heights = [1.12, 0.78, 0.95, 0.72, 1.02, 0.84]
    for i, h in enumerate(heights):
        a = math.radians(60 * i)
        yaw = a - math.pi / 2 + math.radians(random.uniform(-7, 7))
        w0, d0 = random.uniform(0.62, 0.72), 0.40
        w1, d1 = w0 * 0.74, d0 * 0.8
        z0, z1 = 0.07, TOP + h
        tmp = bmesh.new()
        tbox(tmp, 0, 0, z0, z1, w0, d0, w1, d1, bev=0.06)
        tmp.normal_update()
        # slanted, chipped top: tilt the top verts
        slope = random.choice((-1, 1)) * random.uniform(0.10, 0.22)
        for v in tmp.verts:
            if v.co.z > z1 - 0.07: v.co.z += slope * v.co.x
        tmp.normal_update()
        front = min((f for f in tmp.faces if f.normal.y < -0.9), key=lambda f: f.normal.y)
        bmesh.ops.inset_individual(tmp, faces=[front], thickness=0.07, depth=-0.015, use_even_offset=True)
        front.material_index = 1
        panel = set(front.verts)
        # golem-like facets: jitter everything but the panel
        for v in tmp.verts:
            if v in panel or v.co.z < 0.2: continue
            v.co += Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-0.6, 0.6))) * 0.045
        lo = Vector((min(v.co.x for v in tmp.verts), min(v.co.y for v in tmp.verts), min(v.co.z for v in tmp.verts)))
        hi = Vector((max(v.co.x for v in tmp.verts), max(v.co.y for v in tmp.verts), max(v.co.z for v in tmp.verts)))
        ch = bmesh.new(); bmesh.ops.create_icosphere(ch, subdivisions=1, radius=1.0)
        sx, sy, sz = random.uniform(0.2, 0.26), random.uniform(0.16, 0.2), random.uniform(0.12, 0.16)
        cx = random.choice((-1, 1)) * random.uniform(0.18, 0.28)
        for v in ch.verts:
            v.co = Vector((v.co.x * sx + random.uniform(-0.02, 0.02) + cx, v.co.y * sy + d0 * 0.5 + 0.08, max(v.co.z * sz + 0.05, -0.02)))
        hull = bmesh.ops.convex_hull(ch, input=ch.verts)
        bmesh.ops.delete(ch, geom=[g for g in hull["geom_interior"] + hull["geom_unused"] if g.is_valid], context="VERTS")
        bmesh.ops.delete(ch, geom=[f for f in ch.faces if f.is_valid and f not in set(g for g in hull["geom"] if isinstance(g, bmesh.types.BMFace))], context="FACES_ONLY")
        bmesh.ops.delete(ch, geom=[v for v in ch.verts if not v.link_faces], context="VERTS")
        ch.normal_update()
        me = bpy.data.meshes.new("c"); ch.to_mesh(me); ch.free(); tmp.from_mesh(me); bpy.data.meshes.remove(me)
        M = Matrix.Translation((STONE_R * math.cos(a), STONE_R * math.sin(a), 0)) @ Matrix.Rotation(yaw, 4, "Z")
        bmesh.ops.transform(tmp, matrix=M, verts=tmp.verts)
        me = bpy.data.meshes.new("t"); tmp.to_mesh(me); tmp.free(); bm.from_mesh(me); bpy.data.meshes.remove(me)
        boxes.append({"i": i, "angle_deg": 60 * i, "yaw_deg": round(math.degrees(yaw), 3),
                      "centre_local": [round(x, 4) for x in ((lo + hi) / 2)], "size_local": [round(x, 4) for x in (hi - lo)],
                      "origin": [round(STONE_R * math.cos(a), 4), round(STONE_R * math.sin(a), 4), 0.0], "height_above_floor": h})
    o = new_obj("Stones", bm, MATS["circle"]); finish(o)
    return o, boxes

def build_collider():
    bm = bmesh.new(); n = 24
    def ring(r, z): return [bm.verts.new((r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n), z)) for k in range(n)]
    a, b, c = ring(3.15, TOP), ring(3.30, 0.04), ring(3.30, -0.08)
    bm.faces.new(a); bm.faces.new(c[::-1])
    for k in range(n):
        j = (k + 1) % n
        bm.faces.new((a[k], b[k], b[j], a[j])); bm.faces.new((b[k], c[k], c[j], b[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = new_obj("Dais_Col", bm, []); return o

# ------------------------------------------------------------------ UVs
def arc_seams(o, rmin=2.5, step_deg=30.0):
    """Cut annular islands (rune channel ring, rim, chamfer, skirt) into arcs so they pack."""
    bm = bmesh.new(); bm.from_mesh(o.data); n = 0
    for e in bm.edges:
        a, b = e.verts[0].co, e.verts[1].co
        ra, rb = Vector((a.x, a.y)).length, Vector((b.x, b.y)).length
        if abs(ra - rb) < 1e-4 and (abs(ra - 0.9) < 1e-3 or abs(ra - 2.55) < 1e-3) and a.z < TOP - 0.01 and b.z < TOP - 0.01:
            e.seam = True; n += 1; continue
        if min(ra, rb) < rmin: continue
        aa, ab = math.degrees(math.atan2(a.y, a.x)), math.degrees(math.atan2(b.y, b.x))
        if abs(aa - ab) > 0.5: continue                       # not a radial/vertical edge
        ph = (aa + 180.0 / N) % step_deg                      # segment boundaries sit at -2.5 + 5k deg
        if min(ph, step_deg - ph) < 0.3: e.seam = True; n += 1
    bm.to_mesh(o.data); bm.free(); return n

def uv_object(o):
    if o.name == "Dais": arc_seams(o, rmin=0.0 if False else 2.5)
    ub.seams_from_sharp(o, angle_deg=30, mark_sharp=True)
    cut = ub.cut_to_disks(o, view_dirs=[(0, -1, 0), (0, 0, 1)])
    uw = ub.unwrap(o, method="BEST")
    return {"cuts": cut.get("cuts"), "unsolved": uw.get("unsolved_faces"), "folding": len(uw.get("folding_islands", []))}

def surface(objs):
    return sum(p.area for o in objs for p in o.data.polygons)

def triangulate(o):
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(o.data); bm.free()

shrine, sinfo = build_shrine()
dais = build_dais()
stones, boxes = build_stones()
col = build_collider()
# collection layout
for cname, objs in (("Shrine", [shrine]), ("SummonCircle", [dais, stones, col])):
    c = bpy.data.collections.new(cname); sc.collection.children.link(c)
    for o in objs:
        sc.collection.objects.unlink(o); c.objects.link(o)

info = {"uv": {}}
for o in (shrine, dais, stones): info["uv"][o.name] = uv_object(o)
# one texel density for both assets: shrine 1024, circle 2048, coverage target ~0.72
A_s, A_c = surface([shrine]), surface([dais, stones])
T0 = min(1024 * math.sqrt(0.70 / A_s), 2048 * math.sqrt(0.70 / A_c))
for fac in (1.0, 0.96, 0.92, 0.88, 0.85, 0.82, 0.79, 0.76, 0.73, 0.70):   # highest shared density that packs both
    T = fac * T0
    for o, res in ((shrine, 1024), (dais, 2048), (stones, 2048)): ub.normalize_texel_density(o, T, res)
    pk_s = ub.pack(shrine, tex_res=1024, scale=False)
    pk_c = ub.pack([dais, stones], tex_res=2048, scale=False)
    print("PACKTRY", round(T, 1), pk_s["fits_tile"], pk_c["fits_tile"])
    if pk_s["fits_tile"] and pk_c["fits_tile"]: break
info.update({"area_m2": {"shrine": round(A_s, 3), "circle": round(A_c, 3)}, "target_px_per_m": round(T, 1),
             "pack_shrine": {k: v for k, v in pk_s.items() if not isinstance(v, (list, dict))},
             "pack_circle": {k: v for k, v in pk_c.items() if not isinstance(v, (list, dict))}})
for o in (shrine, dais, stones, col): triangulate(o)
info["tris"] = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (shrine, dais, stones, col)}
info["glow_tris"] = {o.name: sum(1 for p in o.data.polygons if p.material_index == 1) for o in (shrine, dais, stones)}
info["dims"] = {o.name: [round(x, 3) for x in o.dimensions] for o in (shrine, dais, stones, col)}
info["stone_boxes"] = boxes
info["shrine"] = sinfo
os.makedirs(os.path.dirname(INFO), exist_ok=True)
json.dump(info, open(INFO, "w"), indent=1)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("RESULT " + json.dumps({k: info[k] for k in ("uv", "area_m2", "target_px_per_m", "tris", "glow_tris", "dims", "pack_shrine", "pack_circle")}))
