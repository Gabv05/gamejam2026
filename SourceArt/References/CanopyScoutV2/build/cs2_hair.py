# Hair: fit the imported hairstyle (HairHigh, joined copy of HAIR_IMPORT) to the CC4 head, recolour, clear the face, scalp cap.
import bpy, bmesh, math, importlib
import numpy as np
from mathutils import Vector
import cs2_core as C, cs2_parts as P

FIT = dict(s=0.155, sx=0.85, tgt=(-0.010, 0.012, 1.745))
def _ss(e0, e1, x): t = np.clip((x - e0)/(e1 - e0), 0, 1); return t*t*(3 - 2*t)

def fit(name="HairHigh"):
    ob = bpy.data.objects[name]; me = ob.data; n = len(me.vertices)
    o = np.empty(n*3, np.float32); me.attributes["orig"].data.foreach_get("vector", o); o = o.reshape(-1, 3)
    cap = o[o[:, 2] > 3.0]; s = FIT["s"]
    ch = np.array([(cap[:, 0].min() + cap[:, 0].max())/2, (cap[:, 1].min() + cap[:, 1].max())/2, o[:, 2].max()])
    p = (o - ch)*np.array([-s*FIT["sx"], s, s]) + np.array(FIT["tgt"])
    x, y, z = p[:, 0], p[:, 1], p[:, 2]
    # face clearance: shorten the fringe in front of the face so it tucks under the brim; side strands keep hanging
    w = 0.070; ZL = 1.648
    wx = 1.0 - _ss(w - 0.016, w + 0.004, np.abs(x)); wy = _ss(-0.005, -0.04, y)
    k = 1.0 - 0.90*wx*wy
    p[:, 2] = np.where(z < ZL, ZL + (z - ZL)*k, z)
    # keep the braid behind the back: shear it out past the jacket/neck surface, per height band
    bv = C.bvh_of(*[nme for nme in ("CS2_Jacket", "CS2_Body", "CS2_JacketTrim") if nme in bpy.data.objects])
    lowm = np.where(p[:, 2] < 1.56)[0]; zb = np.arange(1.04, 1.58, 0.02); need = np.zeros(len(zb))
    if len(lowm):
        sub = lowm[::max(1, len(lowm)//6000)]
        for i in sub:
            q = p[i]
            if q[1] < 0.0: continue
            loc, nn, fi, dd = bv.ray_cast(Vector((float(q[0]), 1.0, float(q[2]))), Vector((0, -1, 0)), 2.0)
            if loc is not None:
                b = int(np.clip((q[2] - zb[0])/0.02, 0, len(zb) - 1)); need[b] = max(need[b], loc.y + 0.006 - q[1])
        for _ in range(3): need = np.maximum(need, (np.roll(need, 1) + need + np.roll(need, -1))/3)
        sh = np.interp(p[:, 2], zb + 0.01, need)*_ss(1.58, 1.54, p[:, 2])*_ss(-0.02, 0.02, p[:, 1])
        p[:, 1] += sh
    # fuller ponytail: widen the braid about its own centreline below the nape
    zz = p[:, 2]; tail = zz < 1.56
    if tail.any():
        bins = np.clip(((zz - 1.04)/0.03).astype(int), 0, 18); cx = np.zeros(19); cy = np.zeros(19)
        for b in range(19):
            sel = tail & (bins == b)
            if sel.any(): cx[b] = np.median(p[sel, 0]); cy[b] = np.median(p[sel, 1])
        zc = 1.04 + (np.arange(19) + 0.5)*0.03; kx = np.interp(zz, zc, cx); ky = np.interp(zz, zc, cy)
        g = 1.0 + 0.75*_ss(1.56, 1.48, zz)
        dd = np.hypot(p[:, 0] - kx, p[:, 1] - ky); g = np.where(dd*(g - 1.0) > 0.022, 1.0 + 0.022/np.maximum(dd, 1e-6), g)
        p[:, 0] = np.where(tail, kx + (p[:, 0] - kx)*g, p[:, 0]); p[:, 1] = np.where(tail, np.maximum(ky + (p[:, 1] - ky)*g, p[:, 1] - 0.0), p[:, 1])
    me.vertices.foreach_set("co", p.ravel().astype(np.float32)); me.update()
    mats = [P.M("hair"), P.M("hairL"), P.M("hairD")]
    me.materials.clear()
    for m in mats: me.materials.append(m)
    return dict(min=p.min(0).round(3).tolist(), max=p.max(0).round(3).tolist(), braid_shift=float(need.max()))

def hairline(y):
    return float(np.interp(y, [-0.10, -0.075, -0.05, -0.02, 0.03, 0.06, 0.12], [1.668, 1.655, 1.630, 1.612, 1.605, 1.565, 1.545]))
def build_cap():
    co = C.co(); n = len(co); head = C.region("head") > 0.5
    ear = (np.abs(co[:, 0]) > 0.079) & (co[:, 2] < 1.603) & (co[:, 1] > -0.005)
    capm = np.array([bool(head[i]) and (not ear[i]) and co[i, 2] > hairline(co[i, 1]) for i in range(n)])
    o = C.shell("CS2_HairCap", capm, 0.004, [P.M("hair")], post=lambda bm: C.edge_smooth(bm, 6))
    return len(o.data.polygons)

# ---------------------------------------------------------------- low-poly hair: re-sweep every strand tube of the import
def strand_blocks():
    """(vertex offset in HairHigh, ring size R, ring count L, material name) for every tube of the import (caps skipped)."""
    out = []; off = 0
    for ob in bpy.data.collections["HAIR_IMPORT"].objects:
        me = ob.data; nv = len(me.vertices); nf = len(me.polygons)
        ls = np.empty(nf, np.int32); me.polygons.foreach_get("loop_total", ls); st = np.empty(nf, np.int32); me.polygons.foreach_get("loop_start", st)
        lv = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", lv)
        mn = np.minimum.reduceat(lv, st); mx = np.maximum.reduceat(lv, st)
        cov = np.zeros(nv + 1, np.int32); np.add.at(cov, mn, 1); np.add.at(cov, mx, -1); cs = np.cumsum(cov)[:nv]
        ends = np.where(cs == 0)[0]; starts = np.concatenate([[0], ends[:-1] + 1])
        for a, b in zip(starts, ends):
            sel = (mn >= a) & (mx <= b) & (ls == 4)
            if not sel.any(): continue
            d = (mx - mn)[sel]; u, c = np.unique(d, return_counts=True); R = int(u[np.argmax(c)]) - 1; n = int(b - a + 1)
            if R < 3 or n % R: continue
            out.append((off + int(a), R, n//R, ob.data.materials[0].name if ob.data.materials else ""))
        off += nv
    return out

def _in_hat(p):
    """True where a point (world) sits inside or above the hat (hidden or poking through)."""
    Mi = P.hat_xform().inverted(); q = Mi @ Vector(p); H = P.HAT
    r = math.hypot(q.x/H["brx"], q.y/H["bry"]); rc = math.hypot(q.x/H["rx"], q.y/H["ry"])
    return q, r, rc

def build_low(seg=0.030, turn=22.0, name="CS2_Hair"):
    hh = bpy.data.objects["HairHigh"].data
    co = np.empty(len(hh.vertices)*3, np.float32); hh.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    blocks = strand_blocks(); bm = bmesh.new(); mnames = []; stats = dict(strands=0, rings=0, dropped=0, mirrored=0)
    jobs = []; mir = []; uvl = bm.loops.layers.uv.new("Channel0"); uv2 = bm.loops.layers.uv.new("HairStrip")
    for (a, R, L, mname) in blocks:
        Pn = co[a:a + R*L].reshape(L, R, 3).astype(np.float64); jobs.append((Pn, mname, False))
        cc = Pn.mean(1)
        if cc[:, 0].mean() > 0.035 and cc[:, 2].min() > 1.50 and (cc[:, 1].max() - cc[:, 1].min()) > 0.05:
            Pm = Pn[:, ::-1, :].copy(); Pm[:, :, 0] *= -1.0; Pm[:, :, 0] -= 0.004; jobs.append((Pm, mname, True)); mir.append(Pm); stats["mirrored"] += 1
    _mirror_high(mir)
    # the import layers near-identical clumps on top of each other: keep one of each (they z-fight as low poly)
    uniq = []; cents = []
    for jb in jobs:
        cj = jb[0].mean(1); dup = False
        for ck in cents:
            if ck.shape == cj.shape and float(np.abs(ck - cj).max()) < 0.004: dup = True; break
            if abs(len(ck) - len(cj)) <= 0 : continue
        if dup: stats["dropped"] += 1; continue
        uniq.append(jb); cents.append(cj)
    jobs = uniq
    for (Pn, mname, _m) in jobs:
        L, R = Pn.shape[:2]; c = Pn.mean(1)
        rad = float(np.linalg.norm(Pn - c[:, None, :], axis=2).mean())
        segl = np.linalg.norm(np.diff(c, axis=0), axis=1); length = float(segl.sum())
        if length < 0.02 or rad < 0.0006: stats["dropped"] += 1; continue
        K = 8 if rad > 0.007 else (6 if rad > 0.003 else (5 if rad > 0.0015 else 4))
        s_len = seg if rad > 0.003 else seg*1.4
        tmin = max(0.0012, 0.22*rad)
        # pick rings: by arc length and accumulated turning
        tang = np.gradient(c, axis=0); tang /= np.maximum(np.linalg.norm(tang, axis=1, keepdims=True), 1e-9)
        keep = [0]; acc_l = 0.0; acc_a = 0.0
        for j in range(1, L):
            acc_l += segl[j-1]; acc_a += math.degrees(math.acos(float(np.clip(tang[j] @ tang[j-1], -1, 1))))
            if (acc_l >= s_len or acc_a >= turn) and acc_l >= 0.006: keep.append(j); acc_l = 0.0; acc_a = 0.0
        if keep[-1] != L - 1:
            if len(keep) > 1 and np.linalg.norm(c[L-1] - c[keep[-1]]) < 0.006: keep[-1] = L - 1
            else: keep.append(L - 1)
        if len(keep) < 2: stats["dropped"] += 1; continue
        if mname not in mnames: mnames.append(mname)
        mi = mnames.index(mname)
        # parallel-transported frame
        t0 = tang[keep[0]]; u = np.cross(t0, [0, 0, 1.0]); 
        if np.linalg.norm(u) < 1e-4: u = np.cross(t0, [1.0, 0, 0])
        u /= np.linalg.norm(u); rings = []
        for j in keep:
            t = tang[j]; u = u - t*(u @ t); u /= max(np.linalg.norm(u), 1e-9); v = np.cross(t, u)
            Q = Pn[j] - c[j]; ring = []
            for k in range(K):
                th = 2*math.pi*k/K; d = u*math.cos(th) + v*math.sin(th)
                i = int(np.argmax(Q @ d)); q = Pn[j][i]; ext = float(Q[i] @ d)
                ring.append(bm.verts.new(q + d*max(0.0, tmin - ext)))
            rings.append(ring)
        Wd = 2*math.pi*max(rad, tmin); vv = [0.0]
        for i in range(1, len(keep)): vv.append(vv[-1] + float(np.linalg.norm(c[keep[i]] - c[keep[i-1]])))
        def setuv(f, uvs):
            for lp, q in zip(f.loops, uvs): lp[uvl].uv = q; lp[uv2].uv = q
        for i in range(len(rings) - 1):
            A, B = rings[i], rings[i+1]
            for k in range(K):
                f = bm.faces.new((A[k], A[(k+1) % K], B[(k+1) % K], B[k])); f.material_index = mi
                setuv(f, ((k/K*Wd, vv[i]), ((k+1)/K*Wd, vv[i]), ((k+1)/K*Wd, vv[i+1]), (k/K*Wd, vv[i+1])))
        for ring, j, flip, v0, dv in ((rings[0], keep[0], True, vv[0], -Wd/K*0.8), (rings[-1], keep[-1], False, vv[-1], Wd/K*0.8)):
            cv = bm.verts.new(c[j])
            for k in range(K):
                if flip: f = bm.faces.new((ring[(k+1) % K], ring[k], cv)); setuv(f, (((k+1)/K*Wd, v0), (k/K*Wd, v0), ((k+0.5)/K*Wd, v0 + dv)))
                else: f = bm.faces.new((ring[k], ring[(k+1) % K], cv)); setuv(f, ((k/K*Wd, v0), ((k+1)/K*Wd, v0), ((k+0.5)/K*Wd, v0 + dv)))
                f.material_index = mi
        stats["strands"] += 1; stats["rings"] += len(keep)
    # drop what the hat hides; tuck whatever pokes through the brim back under it
    Mi = P.hat_xform().inverted(); Mx = P.hat_xform(); H = P.HAT; hide = set(); bm.verts.index_update()
    for vtx in bm.verts:
        q = Mi @ vtx.co; rc = math.hypot(q.x/H["rx"], q.y/H["ry"]); rb = math.hypot(q.x/H["brx"], q.y/H["bry"])
        if q.z > -0.004 and rc < 0.97: hide.add(vtx)
        elif q.z > -0.010 and rb < 1.0:
            q.z = -0.010 - 0.004*max(0.0, 1 - rb) - 0.0007*(vtx.index % 9); vtx.co = Mx @ q
    dele = [f for f in bm.faces if all(v in hide for v in f.verts)]
    stats["hat_hidden_faces"] = len(dele)
    bmesh.ops.delete(bm, geom=dele, context='FACES'); bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=2e-5)
    pal = {"Material.003": "hairD", "Material.005": "hairL", "Material.011": "hair"}
    o = C.finish(name, bm, [P.M(pal.get(m, "hair")) for m in mnames], recalc=True)
    def bl(cc):
        t = max(0.0, min(1.0, (1.50 - cc.z)/0.10)); t2 = max(0.0, min(1.0, (1.40 - cc.z)/0.10))
        return [("CC_Base_Head", 1 - t), ("CC_Base_NeckTwist01", t*(1 - t2)), ("CC_Base_Spine02", t*t2)]
    C.skin_rigid(o, None, blend=bl)
    stats["tris"] = sum(len(p.vertices) - 2 for p in o.data.polygons); stats["verts"] = len(o.data.vertices)
    return stats

def _mirror_high(mir, name="HairHighMirror"):
    """Bake source for the mirrored clumps (same tubes as the import, reflected)."""
    C.kill(name)
    if not mir: return
    vs = []; fs = []; off = 0
    for Pm in mir:
        L, R = Pm.shape[:2]; vs.append(Pm.reshape(-1, 3))
        j = np.arange(L - 1)[:, None]; k = np.arange(R)[None, :]; k2 = (k + 1) % R
        q = np.stack([j*R + k, j*R + k2, (j + 1)*R + k2, (j + 1)*R + k], axis=-1).reshape(-1, 4) + off; fs.append(q); off += L*R
    me = bpy.data.meshes.new(name); V = np.concatenate(vs); F = np.concatenate(fs)
    me.vertices.add(len(V)); me.vertices.foreach_set("co", V.ravel().astype(np.float32))
    me.loops.add(F.size); me.loops.foreach_set("vertex_index", F.ravel().astype(np.int32))
    me.polygons.add(len(F)); me.polygons.foreach_set("loop_start", (np.arange(len(F))*4).astype(np.int32)); me.polygons.foreach_set("loop_total", np.full(len(F), 4, np.int32))
    me.update(calc_edges=True); me.validate()
    for pl in me.polygons: pl.use_smooth = True
    me.materials.append(P.M("hair"))
    ob = bpy.data.objects.new(name, me); C.coll("HAIR_SRC").objects.link(ob)
