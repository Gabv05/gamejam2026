# Lists coplanar, same-facing, overlapping faces between different islands (z-fighting) in meshes.
# Usage in Blender: g={}; exec(open(path).read(), g); g["zfight"]([obj, ...]) -> list of (center, normal, area)
import bpy, bmesh
from collections import defaultdict
from mathutils import Vector

def _islands(bm):
    isl = {}; cur = 0
    for v in bm.verts:
        if v.index in isl: continue
        stack = [v]; isl[v.index] = cur
        while stack:
            x = stack.pop()
            for e in x.link_edges:
                o = e.other_vert(x)
                if o.index not in isl: isl[o.index] = cur; stack.append(o)
        cur += 1
    return isl

def zfight(objs, min_area=1e-4, tol=2e-3):
    faces = []
    for oi, ob in enumerate(objs):
        bm = bmesh.new(); bm.from_mesh(ob.data); bm.transform(ob.matrix_world); bm.verts.index_update()
        isl = _islands(bm)
        for f in bm.faces:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            co = [v.co.copy() for v in f.verts]
            u, w = [i for i in range(3) if i != ax]
            faces.append(((ax, tuple(round(c, 2) for c in n), round(n.dot(co[0]) / tol)), (oi, isl[f.verts[0].index]),
                          min(c[u] for c in co), max(c[u] for c in co), min(c[w] for c in co), max(c[w] for c in co), co[0][ax], ax, u, w))
        bm.free()
    buckets = defaultdict(list)
    for f in faces: buckets[f[0]].append(f)
    hits = []
    for k, fs in buckets.items():
        fs.sort(key=lambda f: f[2])
        for i, a in enumerate(fs):
            for b in fs[i + 1:]:
                if b[2] >= a[3]: break
                if a[1] == b[1]: continue
                ou = min(a[3], b[3]) - max(a[2], b[2]); ow = min(a[5], b[5]) - max(a[4], b[4])
                if ou > 1e-3 and ow > 1e-3 and ou * ow > min_area:
                    c = [0, 0, 0]; c[a[7]] = a[6]; c[a[8]] = (max(a[2], b[2]) + min(a[3], b[3])) / 2; c[a[9]] = (max(a[4], b[4]) + min(a[5], b[5])) / 2
                    hits.append((tuple(round(x, 2) for x in c), str(k[1]), round(ou * ow, 3), objs[a[1][0]].name, objs[b[1][0]].name))
    return hits
