# Canopy Scout build helpers (JAM-014 rework). Blender 4.4. Runs in the live session or headless.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

ARM = "Female"; SRC = "Body"; LOW = "LOW"
_cache = {}

def srgb(h):
    h = h.lstrip('#'); c = [int(h[i:i+2], 16)/255 for i in (0, 2, 4)]
    return tuple(((x/12.92) if x <= 0.04045 else ((x+0.055)/1.055)**2.4) for x in c) + (1.0,)

def mat(name, hexcol=None, rough=0.85, metal=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    if hexcol:
        if not b.inputs["Base Color"].is_linked: b.inputs["Base Color"].default_value = srgb(hexcol)
        m.diffuse_color = srgb(hexcol)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    m.use_backface_culling = False
    return m

def coll(name=LOW):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c)
    return c

def src(): return bpy.data.objects[SRC]
def arm(): return bpy.data.objects[ARM]

def weights():
    if "W" not in _cache:
        o = src(); n = len(o.data.vertices); W = {g.name: np.zeros(n, np.float32) for g in o.vertex_groups}
        names = [g.name for g in o.vertex_groups]
        for v in o.data.vertices:
            for g in v.groups: W[names[g.group]][v.index] = g.weight
        _cache["W"] = W
        co = np.empty(n*3, np.float32); o.data.vertices.foreach_get("co", co); _cache["co"] = co.reshape(-1, 3)
    return _cache["W"]

def co():
    weights(); return _cache["co"]

def wsum(*subs, side=None):
    W = weights(); out = np.zeros(len(co()), np.float32)
    for k, a in W.items():
        if side and ("_%s_" % side) not in k: continue
        if any(s in k for s in subs): out += a
    return out

FING = ["Thumb", "Index", "Mid", "Ring", "Pinky"]
def region(kind, side=None):
    W = weights(); out = np.zeros(len(co()), np.float32)
    for k, a in W.items():
        if side and ("_%s_" % side) not in k: continue
        toe = "Toe" in k
        isf = any(f in k for f in FING) and not toe
        if kind == "arm" and (("Upperarm" in k) or ("Forearm" in k) or ("Elbow" in k) or ("Hand" in k) or isf): out += a
        elif kind == "upperarm" and ("Upperarm" in k): out += a
        elif kind == "hand" and (("Hand" in k) or isf): out += a
        elif kind == "leg" and (("Thigh" in k) or ("Calf" in k) or ("Knee" in k) or ("Foot" in k) or toe): out += a
        elif kind == "torso" and any(s in k for s in ("Pelvis", "Waist", "Spine", "Clavicle", "Ribs", "Breast")): out += a
        elif kind == "head" and any(s in k for s in ("Head", "Jaw", "Neck")): out += a
    return out

def bvh_src():
    if "bvh" not in _cache:
        m = src().data
        _cache["bvh"] = BVHTree.FromPolygons([v.co.copy() for v in m.vertices], [tuple(p.vertices) for p in m.polygons])
    return _cache["bvh"]

def kd_src():
    if "kd" not in _cache:
        m = src().data; kd = KDTree(len(m.vertices))
        for v in m.vertices: kd.insert(v.co, v.index)
        kd.balance(); _cache["kd"] = kd
    return _cache["kd"]

def bvh_of(*names):
    vs = []; ps = []
    for n in names:
        m = bpy.data.objects[n].data; off = len(vs)
        vs += [v.co.copy() for v in m.vertices]; ps += [tuple(i+off for i in p.vertices) for p in m.polygons]
    return BVHTree.FromPolygons(vs, ps)

def kill(name):
    o = bpy.data.objects.get(name)
    if o:
        me = o.data; bpy.data.objects.remove(o, do_unlink=True)
        if me and me.users == 0: bpy.data.meshes.remove(me)

def finish(name, bm, mats, smooth=True, recalc=True, collection=LOW, autosmooth=None):
    """bm -> object in LOW, parented to the CC4 armature with an Armature modifier and all vertex groups."""
    kill(name)
    if recalc: bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m if not isinstance(m, str) else bpy.data.materials[m])
    o = bpy.data.objects.new(name, me); coll(collection).objects.link(o)
    for g in src().vertex_groups: o.vertex_groups.new(name=g.name)
    for p in me.polygons: p.use_smooth = smooth
    o.parent = arm()
    md = o.modifiers.new("Armature", 'ARMATURE'); md.object = arm()
    return o

def skin_rigid(o, bone, blend=None):
    """All weight on one deform group. blend: fn(co)->[(bone,w),...] for per-vertex mixes."""
    for g in o.vertex_groups: g.remove(range(len(o.data.vertices)))
    for v in o.data.vertices:
        pairs = blend(v.co) if blend else [(bone, 1.0)]
        for b, w in pairs:
            if w > 0.001:
                g = o.vertex_groups.get(b) or o.vertex_groups.new(name=b)
                g.add([v.index], w, 'REPLACE')

def skin_near(o, k=1):
    """Copy weights from the nearest source-body vertex (surface-conforming parts)."""
    kd = kd_src(); sv = src().data.vertices; names = [g.name for g in src().vertex_groups]
    for g in o.vertex_groups: g.remove(range(len(o.data.vertices)))
    for v in o.data.vertices:
        _, idx, _ = kd.find(v.co)
        for g in sv[idx].groups:
            if g.weight > 0.001: o.vertex_groups[names[g.group]].add([v.index], g.weight, 'REPLACE')

def shell(name, mask, offset, mats, smooth_iters=0, bisects=(), matfn=None, post=None):
    """Garment shell: duplicate masked body faces (weights come along), cut clean hems, smooth, push out."""
    bm = bmesh.new(); bm.from_mesh(src().data)
    bm.verts.ensure_lookup_table()
    dele = [f for f in bm.faces if not all(mask[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=dele, context='FACES')
    for (pc, pn, flt) in bisects:
        geom = [e for e in (bm.verts[:] + bm.edges[:] + bm.faces[:])
                if flt is None or flt(e.co if isinstance(e, bmesh.types.BMVert) else
                                      (e.calc_center_median() if isinstance(e, bmesh.types.BMFace) else (e.verts[0].co+e.verts[1].co)/2))]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector(pc), plane_no=Vector(pn).normalized(), clear_outer=True, dist=1e-5)
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    for _ in range(smooth_iters):
        inner = [v for v in bm.verts if not v.is_boundary]
        bmesh.ops.smooth_vert(bm, verts=inner, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update()
    for v in bm.verts:
        d = offset(v.co) if callable(offset) else offset
        v.co += v.normal * d
    if post: post(bm)
    if matfn:
        for f in bm.faces: f.material_index = matfn(f.calc_center_median())
    else:
        for f in bm.faces: f.material_index = 0
    return finish(name, bm, mats, recalc=False)

def cr(points, n=8):
    """Catmull-Rom resample through control points."""
    P = [Vector(p) for p in points]; P = [P[0]] + P + [P[-1]]; out = []
    for i in range(1, len(P)-2):
        for j in range(n):
            t = j/n; p0, p1, p2, p3 = P[i-1], P[i], P[i+1], P[i+2]
            out.append(0.5*((2*p1) + (-p0+p2)*t + (2*p0-5*p1+4*p2-p3)*t*t + (-p0+3*p1-3*p2+p3)*t*t*t))
    out.append(P[-2].copy()); return out

def lerp_list(vals, n):
    vals = list(vals)
    if len(vals) == n: return vals
    xs = np.linspace(0, len(vals)-1, n); return list(np.interp(xs, range(len(vals)), vals))

def sweep(bm, pts, rx, ry=None, nseg=8, upc=None, up=None, cap=True, mi=0, phase=0.0, closed=False):
    """Tube along pts with elliptical section. upc: 'outward from this centre' frame hint (hair on a skull)."""
    pts = [Vector(p) for p in pts]; n = len(pts)
    rx = lerp_list(rx, n) if hasattr(rx, '__len__') else [rx]*n
    ry = rx if ry is None else (lerp_list(ry, n) if hasattr(ry, '__len__') else [ry]*n)
    rings = []; prev = Vector(up) if up is not None else None
    for i, p in enumerate(pts):
        if closed: t = (pts[(i+1) % n] - pts[(i-1) % n]).normalized()
        else: t = (pts[min(i+1, n-1)] - pts[max(i-1, 0)]).normalized()
        if upc is not None: nn = p - Vector(upc)
        elif prev is not None: nn = prev
        else: nn = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
        nn = nn - t*nn.dot(t)
        if nn.length < 1e-6: nn = t.orthogonal()
        nn.normalize(); b = t.cross(nn); prev = nn
        rings.append([bm.verts.new(p + b*(math.cos(a)*rx[i]) + nn*(math.sin(a)*ry[i]))
                      for a in [phase + 2*math.pi*k/nseg for k in range(nseg)]])
    faces = []
    rng = range(n) if closed else range(n-1)
    for i in rng:
        A = rings[i]; B = rings[(i+1) % n]
        for k in range(nseg):
            f = bm.faces.new((A[k], A[(k+1) % nseg], B[(k+1) % nseg], B[k])); f.material_index = mi; faces.append(f)
    if cap and not closed:
        for R, flip in ((rings[0], True), (rings[-1], False)):
            f = bm.faces.new(R[::-1] if flip else R); f.material_index = mi; faces.append(f)
    return rings, faces

def ellipsoid(bm, c, r, mi=0, u=12, v=8, rot=None):
    res = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    M = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot is not None else Matrix.Identity(4)) @ Matrix.Diagonal((r[0], r[1], r[2], 1.0))
    vs = res["verts"]
    for vv in vs: vv.co = M @ vv.co
    fs = set(f for vv in vs for f in vv.link_faces)
    for f in fs: f.material_index = mi
    return vs

def ray_out(bvh, origin, d, maxd=1.0):
    """Inside-out cast: first surface hit going outward from an interior point."""
    loc, nrm, idx, dist = bvh.ray_cast(Vector(origin), Vector(d).normalized(), maxd)
    return loc

def ray_in(bvh, center, d, far=0.6):
    """Outside-in cast toward an interior point: the outermost surface in direction d."""
    d = Vector(d).normalized(); loc, nrm, idx, dist = bvh.ray_cast(Vector(center) + d*far, -d, far)
    return loc

def band(bm, bvh, center, normal, width, thick, offset=0.0, n=32, mi=0, grow=None, blur=2, taper=0.0, outer=False):
    """Strap/belt/cuff that hugs a surface: ring of rays from an interior axis point in the plane (center, normal)."""
    c = Vector(center); nz = Vector(normal).normalized(); u = nz.orthogonal().normalized(); v = nz.cross(u)
    dirs = []; rad = []
    for k in range(n):
        a = 2*math.pi*k/n; d = (u*math.cos(a) + v*math.sin(a)); hit = ray_in(bvh, c, d) if outer else ray_out(bvh, c, d)
        dirs.append(d); rad.append((hit - c).length if hit is not None else None)
    known = [r for r in rad if r is not None]; fb = sum(known)/len(known) if known else 0.1
    rad = [r if r is not None else fb for r in rad]
    for _ in range(blur): rad = [(rad[k-1] + 2*rad[k] + rad[(k+1) % n])/4 for k in range(n)]
    rings = []
    for k in range(n):
        r0 = rad[k] + offset - 0.004; r1 = rad[k] + offset + thick
        if grow: r1 += grow(dirs[k])
        h = width/2
        rings.append([bm.verts.new(c + dirs[k]*r0 - nz*h), bm.verts.new(c + dirs[k]*r1 - nz*(h - taper)),
                      bm.verts.new(c + dirs[k]*r1 + nz*(h - taper)), bm.verts.new(c + dirs[k]*r0 + nz*h)])
    for k in range(n):
        A = rings[k]; B = rings[(k+1) % n]
        for j in range(3):
            f = bm.faces.new((A[j], B[j], B[j+1], A[j+1])); f.material_index = mi
    return rings, rad, dirs

def patch(bm, bvh, poly, ray=(0, 1, 0), start=1.0, offset=0.006, cuts=3, mi=0, thick=0.0, reach=None):
    """Flat polygon (3D points on a plane facing -ray) subdivided and shrink-projected along ray onto a surface."""
    for v0 in bm.verts: v0.tag = True
    r = Vector(ray).normalized(); vs = [bm.verts.new(Vector(p)) for p in poly]
    for v0 in vs: v0.tag = False
    f = bm.faces.new(vs)
    res = bmesh.ops.triangulate(bm, faces=[f]); faces = res["faces"]
    edges = list({e for ff in faces for e in ff.edges})
    if cuts:
        bmesh.ops.subdivide_edges(bm, edges=edges, cuts=cuts, use_grid_fill=True)
    verts = [v0 for v0 in bm.verts if not v0.tag]
    miss = []; hits = []
    # reach: a hit deeper than this past the nearest one is the far side seen through an opening, so it counts as a miss
    cast = [(vv, bvh.ray_cast(vv.co - r*start, r, start*3)[0]) for vv in verts]
    near = min(((loc - vv.co).dot(r) for vv, loc in cast if loc is not None), default=0.0)
    for vv, loc in cast:
        d = None if loc is None else (loc - vv.co).dot(r)
        if d is not None and (reach is None or d - near <= reach): hits.append((vv.co.copy(), d)); vv.co = loc - r*offset
        else: miss.append(vv)
    for vv in miss:
        if not hits: continue
        q = vv.co + r*min(hits, key=lambda h: (h[0] - vv.co).length_squared)[1]
        # with reach set, a vert over the opening is pulled back to the garment's edge so the patch ends on the cloth
        vv.co = (bvh.find_nearest(q)[0] if reach is not None else q) - r*offset
    if reach is not None and miss:
        bmesh.ops.remove_doubles(bm, verts=[v0 for v0 in miss if v0.is_valid], dist=0.002)
        bmesh.ops.dissolve_degenerate(bm, edges=[e for e in bm.edges if not e.verts[0].tag or not e.verts[1].tag], dist=1e-4)
        verts = [v0 for v0 in bm.verts if not v0.tag]
    bm.normal_update()
    for ff in {f2 for vv in verts for f2 in vv.link_faces}:
        ff.material_index = mi
        if ff.normal.dot(r) > 0: ff.normal_flip()
    return list(verts)

def bone(name):
    b = arm().data.bones[name]; return (arm().matrix_world @ b.head_local).copy(), (arm().matrix_world @ b.tail_local).copy()

# ---- V2 additions
def edge_smooth(bm, iters=6):
    for _ in range(iters):
        new = {}
        for v in bm.verts:
            if v.is_boundary:
                nb = [e.other_vert(v).co for e in v.link_edges if e.is_boundary]
                if len(nb) == 2: new[v] = (v.co*2 + nb[0] + nb[1])/4
        for v, c2 in new.items(): v.co = c2

def box(bm, c, u, v, n, hu, hv, hn, bevel=0.006, mi=0, seg=2, taper=1.0):
    """Rounded box centred at c with axes u (width), v (height), n (depth); taper narrows the -v end."""
    u = Vector(u).normalized(); v = Vector(v).normalized(); n = Vector(n).normalized(); c = Vector(c)
    res = bmesh.ops.create_cube(bm, size=2.0); vs = res["verts"]
    for vv in vs:
        p = vv.co.copy(); k = taper if p.y < 0 else 1.0
        vv.co = c + u*(p.x*hu*k) + v*(p.y*hv) + n*(p.z*hn*(k if taper != 1.0 else 1.0))
    fs = list({f for vv in vs for f in vv.link_faces}); es = list({e for f in fs for e in f.edges})
    if bevel > 0:
        r = bmesh.ops.bevel(bm, geom=es, offset=bevel, segments=seg, affect='EDGES', profile=0.5)
        fs = list({f for f in bm.faces if f not in _prev(bm, fs)}) if False else None
    return vs

def tag_new(bm):
    """Call before building: returns a function that sets material_index on every face created since."""
    old = set(bm.faces)
    def done(mi):
        for f in bm.faces:
            if f not in old: f.material_index = mi
    return done

def orient_islands(bm, want):
    """Make every connected island wind consistently and face want(centre) (a direction); closed islands face outward."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.normal_update()
    seen = set()
    for f0 in bm.faces:
        if f0 in seen: continue
        isl = [f0]; seen.add(f0); st = [f0]
        while st:
            f = st.pop()
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen: seen.add(g); isl.append(g); st.append(g)
        if all(e.is_manifold for f in isl for e in f.edges): continue        # closed: recalc already points it outward
        n = Vector((0, 0, 0)); c = Vector((0, 0, 0)); a = 0.0
        for f in isl: ar = f.calc_area(); n += f.normal*ar; c += f.calc_center_median()*ar; a += ar
        if a > 0 and n.dot(Vector(want(c/a))) < 0: bmesh.ops.reverse_faces(bm, faces=isl)
