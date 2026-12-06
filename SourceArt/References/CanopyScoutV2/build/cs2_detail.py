# Canopy Scout V2 surface detail: per-vertex contact shading (CS2_AO colour attribute) and stitched seams (DETAIL collection, bake source).
import bpy, bmesh, math, random
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import cs2_core as C, cs2_parts as P

def _low(): return [o for o in bpy.data.collections["LOW"].objects if o.type == 'MESH']

def bake_ao(dist=0.16, rays=40, seed=3):
    """Occlusion of every LOW vertex by all LOW parts, stored as the point colour attribute CS2_AO (1 = open, 0 = buried)."""
    objs = _low(); V = []; T = []; base = 0
    for o in objs:
        me = o.data; me.calc_loop_triangles(); mw = o.matrix_world
        V += [mw @ v.co for v in me.vertices]; T += [tuple(base + i for i in t.vertices) for t in me.loop_triangles]; base += len(me.vertices)
    bvh = BVHTree.FromPolygons(V, T, epsilon=0.0); rnd = random.Random(seed); dirs = []
    while len(dirs) < rays:                                   # cosine-weighted hemisphere, z up
        u, v = rnd.random(), rnd.random(); r = math.sqrt(u); a = 2*math.pi*v
        dirs.append((r*math.cos(a), r*math.sin(a), math.sqrt(1 - u)))
    out = {}
    for o in objs:
        me = o.data; mw = o.matrix_world; rot = mw.to_3x3(); vals = np.ones(len(me.vertices), np.float32)
        for v in me.vertices:
            n = (rot @ v.normal).normalized(); p = mw @ v.co + n*0.0015
            t = n.orthogonal().normalized(); b = n.cross(t); occ = 0.0
            for dx, dy, dz in dirs:
                d = t*dx + b*dy + n*dz; hit = bvh.ray_cast(p, d, dist)
                if hit[0] is not None: occ += 1.0 - (hit[3]/dist)**2
            vals[v.index] = 1.0 - occ/rays
        # one smoothing pass over edges so coarse parts do not show per-vertex speckle
        e = np.empty(len(me.edges)*2, np.int32); me.edges.foreach_get("vertices", e); e = e.reshape(-1, 2)
        acc = vals.copy(); cnt = np.ones(len(vals), np.float32)
        np.add.at(acc, e[:, 0], vals[e[:, 1]]); np.add.at(acc, e[:, 1], vals[e[:, 0]]); np.add.at(cnt, e[:, 0], 1); np.add.at(cnt, e[:, 1], 1)
        vals = 0.5*vals + 0.5*acc/cnt
        a = me.color_attributes.get("CS2_AO")
        if a is not None: me.color_attributes.remove(a)
        a = me.color_attributes.new("CS2_AO", 'FLOAT_COLOR', 'POINT')
        a.data.foreach_set("color", np.column_stack([vals, vals, vals, np.ones_like(vals)]).astype(np.float32).ravel())
        out[o.name] = round(float(vals.mean()), 3)
    return out

def _chains(edges):
    """Order (v0, v1) edge keys into polylines of vertex indices."""
    adj = {}
    for a, b in edges: adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    left = set(frozenset(e) for e in edges); res = []
    while left:
        ends = [v for v in adj if len(adj[v]) != 2 and any(frozenset((v, w)) in left for w in adj[v])]
        s = ends[0] if ends else next(iter(next(iter(left))))
        ch = [s]
        while True:
            nx = next((w for w in adj[ch[-1]] if frozenset((ch[-1], w)) in left), None)
            if nx is None: break
            left.discard(frozenset((ch[-1], nx))); ch.append(nx)
            if len(adj[nx]) != 2: break
        if len(ch) > 1: res.append(ch)
    return res

CLOTH = ("jacket", "jacketD", "trouser", "panel", "cuff", "top", "glove", "gloveD")
SKIP = ("lace", "brass", "steel", "button")

def _split(pts, keep):
    """Split a polyline wherever keep(point) fails."""
    res = []; cur = []
    for q in pts:
        if keep is None or keep(q): cur.append(q)
        else:
            if len(cur) > 1: res.append(cur)
            cur = []
    if len(cur) > 1: res.append(cur)
    return res

def _row(out, bvh, pts, offset=0.0, inside=None, kind=0, length=0.0048, gap=0.0030, width=0.0013, lift=0.0009, seam=False):
    """One row of thread stitches along a surface polyline, shifted sideways by offset (towards `inside` when given). seam=True also lays a dark seam line."""
    seg = [(pts[i+1] - pts[i]).length for i in range(len(pts) - 1)]; total = sum(seg)
    if total < 0.025: return 0
    def frame(i, s_loc):
        t = (pts[i+1] - pts[i]).normalized(); p = pts[i] + t*s_loc; h0 = bvh.find_nearest(p)
        if h0[0] is None: return None
        n = h0[1]; side = n.cross(t).normalized()
        if inside is not None and side.dot(inside(i) - p) < 0: side = -side
        return p, t, n, side
    if seam:                                                    # continuous dark groove line under the stitches
        prev = None
        for i in range(len(pts)):
            fr = frame(min(i, len(seg) - 1), 0.0 if i < len(seg) else seg[-1])
            if fr is None: prev = None; continue
            p, t, n, side = fr; a = out.verts.new(p - side*0.0009 + n*0.0004); b = out.verts.new(p + side*0.0009 + n*0.0004)
            if prev is not None:
                f = out.faces.new((prev[0], a, b, prev[1])); f.material_index = 2; f.normal_update()
                if f.normal.dot(n) < 0: f.normal_flip()
            prev = (a, b)
    step = length + gap; k = max(1, int(total/step)); step = total/k; s = step*0.5; acc = 0.0; i = 0; cnt = 0
    for j in range(k):
        while i < len(seg) - 1 and s > acc + seg[i]: acc += seg[i]; i += 1
        if seg[i] > 1e-7:
            fr = frame(i, s - acc)
            if fr is not None:
                p, t, n0, side = fr
                for sg in ((1,) if not seam else (1, -1)):
                    hit = bvh.find_nearest(p + side*offset*sg)
                    if hit[0] is None: continue
                    c, n = hit[0], hit[1]
                    if n.dot(n0) < 0: n = -n
                    sd = n.cross(t).normalized(); h = t*(length*0.5); w = sd*(width*0.5)
                    a0 = out.verts.new(c - h - w + n*lift*0.2); a1 = out.verts.new(c + h - w + n*lift*0.2); r0 = out.verts.new(c - h + n*lift); r1 = out.verts.new(c + h + n*lift)
                    b0 = out.verts.new(c - h + w + n*lift*0.2); b1 = out.verts.new(c + h + w + n*lift*0.2)
                    for q in ((a0, a1, r1, r0), (r0, r1, b1, b0)):
                        fc = out.faces.new(q); fc.material_index = kind; fc.normal_update()
                        if fc.normal.dot(n) < 0: fc.normal_flip()
                    cnt += 1
        s += step
    return cnt

def _world_bm(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world); bm.normal_update(); bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table(); return bm

def _edge_rows(out, bm, bvh, edges, inset, kind=0):
    """edges: {(v0, v1): face on the stitched side}."""
    look = {frozenset(k): v for k, v in edges.items()}; cnt = 0
    for ch in _chains(list(edges)):
        pts = [bm.verts[i].co.copy() for i in ch]
        cnt += _row(out, bvh, pts, offset=inset, inside=lambda i, ch=ch: look[frozenset((ch[i], ch[i+1]))].calc_center_median(), kind=kind)
    return cnt

def build_stitches():
    """Thread stitches: hems and panel joins, sole welts, pouch/pocket outlines, and cut-line seams on trousers, jacket and boots."""
    hems = {"CS2_Jacket": 0.007, "CS2_JacketTrim": 0.004, "CS2_Trousers": 0.006, "CS2_Top": 0.006, "CS2_Glove_L": 0.004, "CS2_Glove_R": 0.004,
            "CS2_Cuff_L": 0.005, "CS2_Cuff_R": 0.005, "CS2_Boot_L": 0.005, "CS2_Boot_R": 0.005, "CS2_Belt": 0.004, "CS2_Hat": 0.006}
    out = bmesh.new(); info = {}
    mats = [C.mat("CS2_thread", "#b7a47c", rough=0.92), C.mat("CS2_threadD", "#cdb98c", rough=0.92), C.mat("CS2_seam", "#2c2418", rough=0.95)]
    # A. open borders and material joins
    for name, inset in hems.items():
        o = bpy.data.objects.get(name)
        if o is None: continue
        bm = _world_bm(o); bvh = BVHTree.FromBMesh(bm); mn = [m.name if m else "" for m in o.data.materials]; edges = {}
        for e in bm.edges:
            fs = e.link_faces; key = (e.verts[0].index, e.verts[1].index)
            if len(fs) == 1:
                if not any(k in mn[fs[0].material_index] for k in SKIP + ("sole",)): edges[key] = fs[0]
            elif len(fs) == 2 and fs[0].material_index != fs[1].material_index:
                na, nb = mn[fs[0].material_index], mn[fs[1].material_index]
                if any(k in na + nb for k in SKIP): continue
                if "sole" in na and "sole" in nb: continue
                if "sole" in na: edges[key] = fs[1]
                elif "sole" in nb: edges[key] = fs[0]
                else: edges[key] = fs[0] if fs[0].material_index > fs[1].material_index else fs[1]
        info[name] = _edge_rows(out, bm, bvh, edges, inset); bm.free()
    # B. outline of the outward-facing panel of closed parts (pouch bodies, flaps, cargo pockets)
    for name in ("CS2_Pouch_FR1", "CS2_Pouch_FR2", "CS2_Pouch_BR", "CS2_Pocket_L", "CS2_Pocket_R"):
        o = bpy.data.objects.get(name)
        if o is None: continue
        bm = _world_bm(o); bvh = BVHTree.FromBMesh(bm); mn = [m.name if m else "" for m in o.data.materials]
        cen = sum((v.co for v in bm.verts), Vector())/len(bm.verts); rad = Vector((cen.x, cen.y - 0.03, 0)).normalized()
        front = {f.index for f in bm.faces if f.normal.dot(rad) > 0.80 and not any(k in mn[f.material_index] for k in SKIP)}
        edges = {}
        for e in bm.edges:
            fs = [f for f in e.link_faces if f.index in front]
            if len(fs) == 1 and len(e.link_faces) == 2: edges[(e.verts[0].index, e.verts[1].index)] = fs[0]
        info[name] = _edge_rows(out, bm, bvh, edges, 0.004, kind=1); bm.free()
    # C. construction seams: plane cuts through the cloth / leather faces, dark seam line with a stitch row either side
    cuts = [("CS2_Trousers", (0, 0.022, 0), (0, 1, 0), lambda q: (abs(q.x) > 0.115 and q.z < 0.96) or (abs(q.x) < 0.085 and q.z < 0.76), 0.0032),
            ("CS2_Trousers", (0, 0, 0), (1, 0, 0), lambda q: q.z > 0.80 and q.y > 0.0, 0.0032),
            ("CS2_Jacket", (0, 0, 0), (1, 0, 0), lambda q: q.y > 0.02, 0.0032),
            ("CS2_Jacket", (0, 0.012, 0), (0, 1, 0), lambda q: abs(q.x) < 0.19 and q.z < 1.32, 0.0032),
            ("CS2_Jacket", (0, 0.020, 0), (0, 1, 0.25), lambda q: 0.07 < abs(q.x) < 0.19 and q.z > 1.40, 0.0032)]
    for sd in "LR":
        o = bpy.data.objects.get("CS2_Boot_" + sd)
        if o is None: continue
        zt = max((o.matrix_world @ v.co).z for v in o.data.vertices); ymin = min((o.matrix_world @ v.co).y for v in o.data.vertices)
        cuts += [(o.name, (0, 0, zt - 0.022), (0, 0, 1), None, 0.0), (o.name, (0, ymin + 0.062, 0.04), (0, 1, -0.45), lambda q: q.z > 0.035, 0.003),
                 (o.name, (0, 0.045, 0.0), (0, 1, 0.30), lambda q: 0.035 < q.z < 0.20, 0.003)]
    for name, co, no, keep, off in cuts:
        o = bpy.data.objects.get(name)
        if o is None: continue
        bm = _world_bm(o); bvh = BVHTree.FromBMesh(bm); mn = [m.name if m else "" for m in o.data.materials]
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if any(k in mn[f.material_index] for k in SKIP + ("sole",))], context='FACES')
        r = bmesh.ops.bisect_plane(bm, geom=bm.faces[:] + bm.edges[:] + bm.verts[:], plane_co=Vector(co), plane_no=Vector(no).normalized(), clear_inner=False, clear_outer=False)
        bm.verts.ensure_lookup_table(); ed = [(e.verts[0].index, e.verts[1].index) for e in r["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]; cnt = 0
        for ch in _chains(ed):
            for pts in _split([bm.verts[i].co.copy() for i in ch], keep):
                cnt += _row(out, bvh, pts, offset=off, seam=off > 0)
        info[name + "/cut"] = info.get(name + "/cut", 0) + cnt; bm.free()
    nq = len(out.faces)
    o = C.finish("CS2_Stitch", out, mats, recalc=False, collection="DETAIL"); C.skin_near(o)
    info["tris"] = nq*2; return info

def trim_neck_strands():
    """Remove hair locks whose tips hang in front of the throat (they read as a black line on the neck). Re-run after cs2_hair.build_low."""
    o = bpy.data.objects["CS2_Hair"]; bm = bmesh.new(); bm.from_mesh(o.data); seen = set(); dele = []
    for v in bm.verts:
        if v.index in seen: continue
        st = [v]; isl = []; seen.add(v.index)
        while st:
            a = st.pop(); isl.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b.index not in seen: seen.add(b.index); st.append(b)
        if any(abs(w.co.x) < 0.06 and w.co.y < 0.0 and 1.36 < w.co.z < 1.52 for w in isl): dele += isl
    bmesh.ops.delete(bm, geom=dele, context='VERTS'); bm.to_mesh(o.data); bm.free(); o.data.update(); return len(dele)
