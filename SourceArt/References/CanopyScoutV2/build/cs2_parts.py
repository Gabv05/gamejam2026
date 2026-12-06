# Canopy Scout V2 (hat / olive jacket / cargo trousers sheet): garments and accessories on the unchanged CC4 base.
import bpy, bmesh, math, importlib
import numpy as np
from mathutils import Vector, Matrix
import cs2_core as C
importlib.reload(C)

PAL = dict(skin="#c48a66", nail="#d3a084", lip="#a8564e", brow="#3a2218", hair="#5b3320", hairL="#7a4a2c", hairD="#2e1a12",
           hat="#6a4a2f", hatband="#3b2a1c", jacket="#74694a", jacketD="#5c5339", top="#ddd2b6",
           trouser="#a78358", panel="#555038", cuff="#8d6e49", belt="#5b3b25", brass="#a98a4b", pouch="#7a553a", pouchD="#63432d",
           rope="#5e7d5a", ropeD="#4f6c4d", steel="#9a9c98", glove="#6c7577", gloveD="#566063", strap="#4a3423",
           boot="#6f4b33", bootD="#5c3d29", sole="#35271e", lace="#8b6c4a", white="#f1eee8", button="#4a4526")
ROUGH = dict(skin=0.62, nail=0.5, hair=0.5, hairL=0.5, hairD=0.55, hat=0.8, hatband=0.65, jacket=0.9, jacketD=0.9, top=0.85,
             trouser=0.9, panel=0.9, cuff=0.9, belt=0.55, brass=0.35, pouch=0.6, pouchD=0.6, rope=0.85, ropeD=0.85, steel=0.3,
             glove=0.8, gloveD=0.8, strap=0.6, boot=0.6, bootD=0.6, sole=0.85, lace=0.8, button=0.5)
METAL = dict(brass=0.9, steel=0.9)
def M(k): return C.mat("CS2_" + k, PAL[k], rough=ROUGH.get(k, 0.8), metal=METAL.get(k, 0.0))

SLEEVE = 0.232      # rolled sleeve ends just above the elbow (upper arm is 0.276 m)
HEM_J = 1.168; HEM_T = 1.192; TOP_T = 1.372; WAIST = 1.012; CUFF = 0.300

def armax(side):
    s, e = C.bone("CC_Base_%s_Upperarm" % side)[0], C.bone("CC_Base_%s_Forearm" % side)[0]
    return s, (e - s).normalized(), (e - s).length
def forax(side):
    e, w = C.bone("CC_Base_%s_Forearm" % side)[0], C.bone("CC_Base_%s_Hand" % side)[0]
    return e, (w - e).normalized(), (w - e).length
def arm_param(side):
    s, d, L = armax(side); return (C.co() - np.array(s)) @ np.array(d)
def legax(side):
    return [C.bone("CC_Base_%s_%s" % (side, n))[0] for n in ("Thigh", "Calf", "Foot")]
def legc(side, z):
    hip, knee, ank = legax(side)
    if z > knee.z: return knee.lerp(hip, min(1.0, (z - knee.z)/(hip.z - knee.z)))
    return ank.lerp(knee, (z - ank.z)/(knee.z - ank.z))

def masks():
    co = C.co(); z = co[:, 2]; x = co[:, 0]; y = co[:, 1]
    torso = C.region("torso") > 0.5; leg = C.region("leg") > 0.5; head = C.region("head") > 0.5
    armL = C.region("arm", "L") > 0.5; armR = C.region("arm", "R") > 0.5
    neck = head | ((z > 1.445) & (np.abs(x) < 0.062) & (y < 0.045)) | ((z > 1.478) & (np.abs(x) < 0.062))
    return dict(co=co, z=z, x=x, y=y, torso=torso, leg=leg, head=head, armL=armL, armR=armR, sL=arm_param("L"), sR=arm_param("R"), neck=neck)

def open_w(z):   # half width of the jacket opening by height
    return np.interp(z, [1.15, 1.25, 1.33, 1.40, 1.47], [0.066, 0.060, 0.066, 0.078, 0.070])

# ---------------------------------------------------------------- body, eyes, face
def glove_mask(side):
    W = C.weights(); w = W["CC_Base_%s_Hand" % side].copy()
    for f in C.FING:
        w = w + W["CC_Base_%s_%s1" % (side, f)]
    e, d, L = forax(side); fp = (C.co() - np.array(e)) @ np.array(d)
    arm = C.region("arm", side) > 0.5
    return (w > 0.5) | (arm & (fp > L*0.86) & (fp < L*1.05) & (C.region("hand", side) < 0.5))

def build_body():
    m = masks(); z = m["z"]; x = m["x"]; y = m["y"]
    chest_vis = (z > 1.352) & (np.abs(x) < 0.112) & (y < 0.035)
    cover = (m["leg"] & (z < 0.985)) | (m["torso"] & (z < 0.985))
    cover |= m["torso"] & (z > 1.212) & ~m["neck"] & ~chest_vis
    cover |= (m["armL"] & (m["sL"] < SLEEVE - 0.03)) | (m["armR"] & (m["sR"] < SLEEVE - 0.03))
    cover |= (z < 0.30)
    bm = bmesh.new(); bm.from_mesh(C.src().data)
    lash = [i for i, mm in enumerate(C.src().data.materials) if "Eyelash" in mm.name]
    dele = [f for f in bm.faces if f.material_index in lash or all(cover[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=dele, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    remap = {i: (0 if "Head" in mm.name else (2 if "Nail" in mm.name else 1)) for i, mm in enumerate(C.src().data.materials)}
    for f in bm.faces: f.material_index = remap[f.material_index]
    head = C.mat("CS2_SkinHead", PAL["skin"], rough=ROUGH["skin"]); nt = head.node_tree
    if not any(n.type == 'TEX_IMAGE' for n in nt.nodes):
        b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        t = nt.nodes.new("ShaderNodeTexImage"); uv = nt.nodes.new("ShaderNodeUVMap"); uv.uv_map = "Channel0"
        t.image = bpy.data.images["T_CS2_FacePaint_1024.png"]; nt.links.new(uv.outputs[0], t.inputs[0]); nt.links.new(t.outputs[0], b.inputs["Base Color"])
    o = C.finish("CS2_Body", bm, [head, M("skin"), M("nail")], recalc=False)
    if o.data.shape_keys is None: pass
    return len(o.data.polygons)

def build_eyes():
    e = bpy.data.objects["Eye"]; bm = bmesh.new(); bm.from_mesh(e.data)
    corn = [i for i, mm in enumerate(e.data.materials) if "Cornea" in mm.name]
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in corn], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    for f in bm.faces: f.material_index = 0
    pole = min((v.co for v in bm.verts if v.co.x > 0), key=lambda c: c.y).copy()
    m = bpy.data.materials.get("CS2_Eye") or bpy.data.materials.new("CS2_Eye"); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes):
        if n.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL"): nt.nodes.remove(n)
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = 0.25
    geo = nt.nodes.new("ShaderNodeNewGeometry"); ab = nt.nodes.new("ShaderNodeVectorMath"); ab.operation = 'ABSOLUTE'
    sep = nt.nodes.new("ShaderNodeSeparateXYZ"); sep2 = nt.nodes.new("ShaderNodeSeparateXYZ"); comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(geo.outputs["Position"], ab.inputs[0]); nt.links.new(ab.outputs[0], sep.inputs[0]); nt.links.new(geo.outputs["Position"], sep2.inputs[0])
    nt.links.new(sep.outputs[0], comb.inputs[0]); nt.links.new(sep2.outputs[1], comb.inputs[1]); nt.links.new(sep2.outputs[2], comb.inputs[2])
    dist = nt.nodes.new("ShaderNodeVectorMath"); dist.operation = 'DISTANCE'; nt.links.new(comb.outputs[0], dist.inputs[0]); dist.inputs[1].default_value = pole
    ramp = nt.nodes.new("ShaderNodeValToRGB"); ramp.color_ramp.interpolation = 'CONSTANT'
    mp = nt.nodes.new("ShaderNodeMath"); mp.operation = 'MULTIPLY'; mp.inputs[1].default_value = 1/0.02; nt.links.new(dist.outputs["Value"], mp.inputs[0])
    el = ramp.color_ramp.elements; el[0].position = 0; el[0].color = C.srgb("#120b08"); el[1].position = 0.0024/0.02; el[1].color = C.srgb("#6b4a26")
    a = el.new(0.0056/0.02); a.color = C.srgb("#2c1a10"); a2 = el.new(0.0063/0.02); a2.color = C.srgb("#e6dcd0")
    nt.links.new(mp.outputs[0], ramp.inputs[0]); nt.links.new(ramp.outputs[0], b.inputs["Base Color"])
    o = C.finish("CS2_Eyes", bm, [m], recalc=False)
    def bl(c):
        nme = "CC_Base_%s_Eye" % ("L" if c.x > 0 else "R")
        return [(nme if nme in C.arm().data.bones else "CC_Base_Head", 1.0)]
    C.skin_rigid(o, None, blend=bl)
    return tuple(round(q, 4) for q in pole)

def _seg_dist(px, pz, pts):
    d = np.full(px.shape, 1e9, np.float32); tpar = np.zeros(px.shape, np.float32); n = len(pts) - 1
    for i in range(n):
        ax, az = pts[i]; bx, bz = pts[i+1]; vx, vz = bx - ax, bz - az; L2 = vx*vx + vz*vz
        t = np.clip(((px - ax)*vx + (pz - az)*vz)/L2, 0, 1); dd = np.hypot(px - (ax + t*vx), pz - (az + t*vz))
        better = dd < d; d = np.where(better, dd, d); tpar = np.where(better, (i + t)/n, tpar)
    return d, tpar
def _ss(e0, e1, x): t = np.clip((x - e0)/(e1 - e0), 0, 1); return t*t*(3 - 2*t)

FACE = dict(brow=[(0.0135, 1.6255), (0.027, 1.6325), (0.043, 1.6345), (0.057, 1.6290)], brow_t=0.0028,
            lash=[(0.0165, 1.5990), (0.0225, 1.6065), (0.031, 1.6100), (0.040, 1.6080), (0.0465, 1.6030), (0.0505, 1.6040)], lash_t=0.0014,
            lash_lo=[(0.019, 1.5955), (0.030, 1.5925), (0.041, 1.5950), (0.0465, 1.6010)], lash_lo_t=0.0006,
            lip=(1.5330, 0.0245, 0.0105), blush=(0.050, 1.565, 0.030, 0.022))
def build_facepaint(size=1024):
    import os
    me = C.src().data; uvl = me.uv_layers["Channel0"].data
    hm = [i for i, mm in enumerate(me.materials) if "Head" in mm.name]
    pos = np.zeros((size, size, 3), np.float32); hit = np.zeros((size, size), bool)
    for p in me.polygons:
        if p.material_index not in hm: continue
        li = list(p.loop_indices); vi = list(p.vertices)
        for k in range(1, len(li) - 1):
            tri = (0, k, k + 1)
            uv = np.array([[uvl[li[t]].uv[0] % 1.0 if uvl[li[t]].uv[0] != 1.0 else 1.0, uvl[li[t]].uv[1]] for t in tri], np.float64)*size
            P = np.array([me.vertices[vi[t]].co[:] for t in tri], np.float32)
            x0 = int(max(0, math.floor(uv[:, 0].min()) - 1)); x1 = int(min(size - 1, math.ceil(uv[:, 0].max()) + 1))
            y0 = int(max(0, math.floor(uv[:, 1].min()) - 1)); y1 = int(min(size - 1, math.ceil(uv[:, 1].max()) + 1))
            if x1 < x0 or y1 < y0: continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            (ax, ay), (bx, by), (cx, cy) = uv; den = (by - cy)*(ax - cx) + (cx - bx)*(ay - cy)
            if abs(den) < 1e-9: continue
            w0 = ((by - cy)*(gx - cx) + (cx - bx)*(gy - cy))/den; w1 = ((cy - ay)*(gx - cx) + (ax - cx)*(gy - cy))/den; w2 = 1 - w0 - w1
            inside = (w0 >= -0.08) & (w1 >= -0.08) & (w2 >= -0.08)
            pp = w0[..., None]*P[0] + w1[..., None]*P[1] + w2[..., None]*P[2]
            sub = pos[y0:y1 + 1, x0:x1 + 1]; sh = hit[y0:y1 + 1, x0:x1 + 1]
            sub[inside] = pp[inside]; sh[inside] = True
    x = np.abs(pos[..., 0]); y = pos[..., 1]; z = pos[..., 2]; front = hit & (y < -0.035)
    col = np.empty((size, size, 3), np.float32); col[:] = C.srgb(PAL["skin"])[:3]
    def mix(c, hexc, a):
        t = np.array(C.srgb(hexc)[:3], np.float32); return c*(1 - a[..., None]) + t*a[..., None]
    bx_, bz_, brx, brz = FACE["blush"]; d = np.hypot((x - bx_)/brx, (z - bz_)/brz); col = mix(col, "#c96a55", 0.30*(1 - _ss(0.1, 1.0, d))*front)
    # soft eye-socket shading and lid tone
    d = np.hypot((x - 0.031)/0.026, (z - 1.606)/0.017); col = mix(col, "#8a5a44", 0.34*(1 - _ss(0.35, 1.0, d))*front)
    lz, lrx, lrz = FACE["lip"]; d = np.hypot(x/lrx, (z - lz)/lrz); col = mix(col, PAL["lip"], 0.78*(1 - _ss(0.72, 1.0, d))*(front & (y < -0.07)))
    d, t = _seg_dist(x, z, FACE["brow"]); th = FACE["brow_t"]*(1.0 - 0.6*t**2)*(0.7 + 0.3*np.minimum(1, t*6)); col = mix(col, PAL["brow"], 0.85*(1 - _ss(th*0.45, th, d))*front)
    d, t = _seg_dist(x, z, FACE["lash"]); th = FACE["lash_t"]*(0.75 + 1.0*t); col = mix(col, "#1a100c", (1 - _ss(th*0.7, th, d))*front)
    d, t = _seg_dist(x, z, FACE["lash_lo"]); th = FACE["lash_lo_t"]; col = mix(col, "#3a241a", 0.7*(1 - _ss(th*0.7, th*1.6, d))*front)
    srgbc = np.where(col <= 0.0031308, col*12.92, 1.055*np.power(np.maximum(col, 1e-8), 1/2.4) - 0.055)
    path = bpy.path.abspath("//../Textures/CanopyScoutV2/T_CS2_FacePaint_1024.png"); os.makedirs(os.path.dirname(path), exist_ok=True)
    img = bpy.data.images.get("T_CS2_FacePaint_1024.png") or bpy.data.images.new("T_CS2_FacePaint_1024.png", size, size)
    px = np.ones((size, size, 4), np.float32); px[..., :3] = srgbc
    img.pixels.foreach_set(px.ravel()); img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    return int(hit.sum())

# ---------------------------------------------------------------- cloth helpers
def barrel(bm, zmin, zmax, a, bf, bb, yc=0.0, n=2.6, xfade=None):
    """Loose cloth: push verts out to a superellipse section (half width a, front depth bf, back depth bb)."""
    for v in bm.verts:
        c = v.co
        if not (zmin < c.z < zmax): continue
        dx = c.x; dy = c.y - yc; r = math.hypot(dx, dy)
        if r < 1e-4: continue
        A = a(c.z) if callable(a) else a; B = (bf(c.z) if callable(bf) else bf) if dy < 0 else (bb(c.z) if callable(bb) else bb)
        ct = abs(dx)/r; st = abs(dy)/r; R = ((ct/A)**n + (st/B)**n)**(-1/n)
        f = 1.0 if xfade is None else xfade(c)
        if R > r: v.co.x += dx/r*(R - r)*f; v.co.y += dy/r*(R - r)*f

def build_top():
    m = masks(); z = m["z"]
    mask = m["torso"] & ~m["armL"] & ~m["armR"] & (z > HEM_T - 0.03) & (z < TOP_T + 0.03)
    bis = [((0, 0, HEM_T), (0, 0, -1), None), ((0, 0, TOP_T), (0, 0, 1), None)]
    def post(bm):
        # a tight top spans the cleavage instead of following it
        for v in bm.verts:
            if v.co.y < -0.05 and abs(v.co.x) < 0.07 and v.co.z > 1.24:
                w = (1 - abs(v.co.x)/0.07)**0.7; v.co.y = min(v.co.y, v.co.y*(1 - w) + (-0.122)*w)
    o = C.shell("CS2_Top", mask, 0.007, [M("top")], smooth_iters=3, bisects=bis, post=post)
    return len(o.data.polygons)

def collar(bm, jacket, bvh, zmin=1.400, width=0.036, mi=0):
    """Fold-down collar: follows the jacket's neck edge and lies on the shoulders and upper back (no free-standing ends)."""
    jb = bmesh.new(); jb.from_mesh(jacket.data)
    vs = {v for e in jb.edges if e.is_boundary for v in e.verts if v.co.z >= zmin and abs(v.co.x) < 0.12}
    ax = Vector((0, 0.03, 0))
    path = [v.co.copy() for v in sorted(vs, key=lambda v: (math.atan2(v.co.y - ax.y, v.co.x) + math.pi/2) % (2*math.pi))]
    jb.free(); n = len(path); up = Vector((0, 0, 1)); rows = []
    def lay(q, d, off):
        loc, nrm, i, dist = bvh.find_nearest(q)
        if nrm.dot(d + up) < 0: nrm = -nrm
        return loc + nrm*off
    for i, p in enumerate(path):
        d = Vector((p.x - ax.x, p.y - ax.y, 0)).normalized()
        e = min(i, n - 1 - i)/3.0; e = min(1.0, e); w = width*(0.55 + 0.45*e*e*(3 - 2*e))
        rows.append([bm.verts.new(c) for c in (p - d*0.004 - up*0.006, p - d*0.001 + up*0.009,
                                               lay(p + d*w*0.5, d, 0.012), lay(p + d*w, d, 0.010), lay(p + d*(w - 0.004), d, 0.002))])
    for A, B in zip(rows, rows[1:]):
        for k in range(4):
            f = bm.faces.new((A[k], A[k+1], B[k+1], B[k])); f.material_index = mi
    return n

def build_jacket():
    m = masks(); z = m["z"]; x = m["x"]; y = m["y"]
    body = (m["torso"] & ~m["neck"]) | (m["armL"] & (m["sL"] < SLEEVE + 0.04)) | (m["armR"] & (m["sR"] < SLEEVE + 0.04))
    opening = (y < np.where(z > 1.36, 0.045, -0.02)) & (np.abs(x) < open_w(z))
    mask = body & (z > HEM_J - 0.03) & ~opening
    bis = [((0, 0, HEM_J), (0, 0, -1), None)]
    sax = {sd: armax(sd) for sd in "LR"}
    for side, sg in (("L", 1), ("R", -1)):
        s, d, L = sax[side]; bis.append((s + d*SLEEVE, d, (lambda c, sg=sg: c.x*sg > 0.17)))
    def off(c):
        o = 0.016
        for sd, sg in (("L", 1), ("R", -1)):
            if c.x*sg > 0.15:
                s, d, L = sax[sd]; t = max(0.0, min(1.0, (c - s).dot(d)/SLEEVE))
                o += 0.005*math.sin(math.pi*min(1.0, t*1.05))**0.7*min(1.0, (c.x*sg - 0.15)/0.03)
        return o
    def post(bm):
        C.edge_smooth(bm, 8)
        a = lambda zz: float(np.interp(zz, [1.16, 1.25, 1.32], [0.150, 0.150, 0.150]))
        bf = lambda zz: float(np.interp(zz, [1.16, 1.24, 1.30], [0.128, 0.134, 0.130]))
        bb = lambda zz: float(np.interp(zz, [1.16, 1.25, 1.32], [0.112, 0.118, 0.125]))
        barrel(bm, HEM_J - 0.01, 1.31, a, bf, bb, yc=0.0, xfade=lambda c: 1.0 - max(0.0, min(1.0, (c.z - 1.25)/0.06)))
    o = C.shell("CS2_Jacket", mask, off, [M("jacket")], smooth_iters=7, bisects=bis, post=post)
    n = len(o.data.polygons)
    # ---- collar, lapels, pocket flaps, buttons, sleeve rolls
    bvh = C.bvh_of("CS2_Jacket"); bm = bmesh.new()
    for sg in (1, -1):
        lap = [(sg*0.050, -1, 1.468), (sg*0.118, -1, 1.428), (sg*0.126, -1, 1.392), (sg*0.092, -1, 1.372), (sg*0.062, -1, 1.270), (sg*0.046, -1, 1.300), (sg*0.040, -1, 1.40)]
        if sg < 0: lap = lap[::-1]
        C.patch(bm, bvh, lap, offset=0.007, cuts=2, mi=1, reach=0.09)
        flap = [(sg*0.074, -1, 1.318), (sg*0.136, -1, 1.322), (sg*0.136, -1, 1.290), (sg*0.105, -1, 1.276), (sg*0.074, -1, 1.286)]
        pk = [(sg*0.078, -1, 1.290), (sg*0.132, -1, 1.292), (sg*0.130, -1, 1.212), (sg*0.080, -1, 1.212)]
        if sg < 0: flap = flap[::-1]; pk = pk[::-1]
        C.patch(bm, bvh, pk, offset=0.004, cuts=2, mi=0)
        C.patch(bm, bvh, flap, offset=0.008, cuts=2, mi=1)
        loc, nn, i, dd = bvh.ray_cast(Vector((sg*0.105, -1, 1.290)), Vector((0, 1, 0)), 3)
        if loc is not None: C.ellipsoid(bm, loc + Vector((0, -0.010, 0)), (0.007, 0.004, 0.007), mi=2, u=8, v=4)
    collar(bm, o, bvh)
    C.orient_islands(bm, lambda c: (0, -1, 0.2))
    o2 = C.finish("CS2_JacketTrim", bm, [M("jacket"), M("jacketD"), M("button")], recalc=False); C.skin_near(o2)
    n += len(o2.data.polygons)
    bs = C.bvh_src()
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); s, d, L = sax[side]
        C.band(bm, bs, s + d*(SLEEVE - 0.018), d, 0.050, 0.020, offset=0.008, n=20, mi=0, taper=0.010)
        C.band(bm, bs, s + d*(SLEEVE - 0.050), d, 0.022, 0.024, offset=0.008, n=20, mi=0, taper=0.008)
        o3 = C.finish("CS2_SleeveRoll_" + side, bm, [M("jacketD")]); C.skin_near(o3); n += len(o3.data.polygons)
    return n

PZ0, PZ1, PX, PY = 0.50, 0.845, 0.106, 0.040
def build_trousers():
    m = masks(); z = m["z"]
    mask = (m["leg"] | (m["torso"] & (z < WAIST + 0.04))) & (z > CUFF - 0.04)
    bis = [((0, 0, CUFF), (0, 0, -1), None), ((0, 0, WAIST), (0, 0, 1), None)]
    def off(c): return 0.012 + 0.006*max(0.0, min(1.0, (c.z - 0.5)/0.3))
    def post(bm):
        for v in bm.verts:
            c = v.co; sd = "L" if c.x > 0 else "R"
            if c.z < 0.93:
                ax = legc(sd, c.z)
                R = float(np.interp(c.z, [0.30, 0.335, 0.40, 0.52, 0.66, 0.84, 0.93], [0.054, 0.074, 0.079, 0.082, 0.092, 0.104, 0.102]))
                dx = c.x - ax.x; dy = c.y - ax.y; r = math.hypot(dx, dy)
                if r > 1e-4 and R > r:
                    nx = ax.x + dx/r*R; ny = ax.y + dy/r*R
                    if (nx > 0) != (c.x > 0) or abs(nx) < 0.004: nx = 0.004 if c.x > 0 else -0.004
                    w = 1.0 - max(0.0, min(1.0, (c.z - 0.84)/0.09))
                    v.co.x = c.x + (nx - c.x)*w; v.co.y = c.y + (ny - c.y)*w
        for _ in range(8):
            zone = [v for v in bm.verts if abs(v.co.x) < 0.055 and 0.70 < v.co.z < 0.95 and not v.is_boundary]
            bmesh.ops.smooth_vert(bm, verts=zone, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
        for _ in range(3):
            inner = [v for v in bm.verts if not v.is_boundary and v.co.z < 0.72]
            bmesh.ops.smooth_vert(bm, verts=inner, factor=0.4, use_axis_x=True, use_axis_y=True, use_axis_z=False)
        for pc, pn in (((0, 0, PZ0), (0, 0, 1)), ((0, 0, PZ1), (0, 0, 1)), ((PX, 0, 0), (1, 0, 0)), ((-PX, 0, 0), (1, 0, 0)), ((0, PY, 0), (0, 1, 0))):
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=Vector(pc), plane_no=Vector(pn), dist=1e-5)
    def matfn(c):
        return 1 if (PZ0 < c.z < PZ1 and abs(c.x) > PX and c.y < PY) else 0
    o = C.shell("CS2_Trousers", mask, off, [M("trouser"), M("panel")], smooth_iters=5, bisects=bis, post=post, matfn=matfn)
    n = len(o.data.polygons)
    bt = C.bvh_of("CS2_Trousers")
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); ax = legc(side, CUFF + 0.012)
        C.band(bm, bt, ax, (0, 0, 1), 0.040, 0.007, offset=0.001, n=18, mi=0, taper=0.006)
        o2 = C.finish("CS2_Cuff_" + side, bm, [M("cuff")]); C.skin_rigid(o2, "CC_Base_%s_Calf" % side); n += len(o2.data.polygons)
        # cargo pocket on the outer thigh panel
        bm = bmesh.new(); a0 = legc(side, 0.66); h = C.ray_out(bt, a0, (sg, -0.15, 0)); nrm = Vector((sg, -0.15, 0)).normalized(); u = Vector((0, 0, 1)).cross(nrm).normalized()
        C.box(bm, h + nrm*0.004, u, (0, 0, 1), nrm, 0.050, 0.070, 0.013, bevel=0.007)
        d1 = C.tag_new(bm); C.box(bm, h + nrm*0.012 + Vector((0, 0, 0.050)), u, (0, 0, 1), nrm, 0.054, 0.026, 0.010, bevel=0.005); d1(1)
        C.ellipsoid(bm, h + nrm*0.024 + Vector((0, 0, 0.036)), (0.006, 0.006, 0.006), mi=2, u=8, v=4)
        o3 = C.finish("CS2_Pocket_" + side, bm, [M("panel"), M("panel"), M("button")]); C.skin_rigid(o3, "CC_Base_%s_ThighTwist01" % side); n += len(o3.data.polygons)
    return n

def build_gloves():
    n = 0
    for side, sg in (("L", 1), ("R", -1)):
        o = C.shell("CS2_Glove_" + side, glove_mask(side), 0.0035, [M("glove")], post=lambda bm: C.edge_smooth(bm, 3)); n += len(o.data.polygons)
        bm = bmesh.new(); e, d, L = forax(side)
        C.band(bm, C.bvh_src(), e + d*(L*0.92), d, 0.026, 0.007, offset=0.004, n=16, mi=0, taper=0.004)
        C.band(bm, C.bvh_src(), e + d*(L*0.865), d, 0.012, 0.006, offset=0.004, n=16, mi=1, taper=0.003)
        o2 = C.finish("CS2_GloveStrap_" + side, bm, [M("strap"), M("gloveD")]); C.skin_near(o2); n += len(o2.data.polygons)
    return n

def build_boots():
    out = 0
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); hip, knee, ank = legax(side)
        def lc(zz):
            c = legc(side, max(zz, ank.z)); return Vector((c.x, c.y + 0.006, zz))
        def fx(y): return ank.x + sg*(0.03 - y)*0.085
        zs = [0.292, 0.25, 0.20, 0.15, 0.105, 0.07]
        srx = [0.057, 0.055, 0.051, 0.049, 0.050, 0.046]; sry = [0.064, 0.062, 0.057, 0.055, 0.056, 0.050]
        C.sweep(bm, [lc(q) for q in zs], srx, sry, nseg=14, up=(0, -1, 0), mi=0)
        C.sweep(bm, [lc(q) for q in (0.300, 0.294, 0.268, 0.262)], [0.057, 0.064, 0.064, 0.058], [0.064, 0.071, 0.071, 0.065], nseg=14, up=(0, -1, 0), mi=1)
        ys = [0.086, 0.070, 0.035, -0.010, -0.060, -0.110, -0.152, -0.176]
        rx = [0.030, 0.042, 0.047, 0.048, 0.050, 0.051, 0.046, 0.026]
        ry = [0.034, 0.050, 0.062, 0.056, 0.045, 0.039, 0.034, 0.020]
        C.sweep(bm, [Vector((fx(y), y, 0.030 + r)) for y, r in zip(ys, ry)], rx, ry, nseg=12, up=(0, 0, 1), mi=0)
        C.ellipsoid(bm, (fx(-0.138), -0.138, 0.062), (0.052, 0.046, 0.036), mi=1, u=12, v=8)
        C.sweep(bm, [Vector((fx(y), y, 0.019)) for y in ys], [r + 0.007 for r in rx], [0.019]*len(ys), nseg=12, up=(0, 0, 1), mi=2)
        C.sweep(bm, [Vector((fx(y), y, 0.012)) for y in (0.090, 0.07, 0.03, 0.005)], [0.034, 0.047, 0.050, 0.046], [0.012]*4, nseg=10, up=(0, 0, 1), mi=2)
        # lug tread blocks under the forefoot and heel
        for y in (-0.165, -0.135, -0.105, -0.075, 0.03, 0.06):
            for s2 in (-1, 1):
                C.box(bm, (fx(y) + s2*0.030, y, 0.006), (1, 0, 0), (0, 1, 0), (0, 0, 1), 0.016, 0.010, 0.008, bevel=0.002, seg=1)
        for f in bm.faces:
            if f.calc_center_median().z < 0.0125 and f.material_index == 0: f.material_index = 2
        def front(zz): c = lc(zz); return Vector((c.x, c.y - float(np.interp(zz, zs[::-1], sry[::-1])) - 0.002, zz))
        rows = [front(0.268), front(0.238), front(0.208), front(0.178), front(0.148), Vector((fx(-0.058), -0.058, 0.124)), Vector((fx(-0.086), -0.086, 0.110))]
        hw = 0.018
        C.sweep(bm, [rows[0] + Vector((0, -0.001, 0.02))] + rows + [rows[-1] + Vector((0, -0.02, -0.006))], 0.016, 0.005, nseg=6, up=(0, -1, 0), mi=1)
        for i, r in enumerate(rows):
            a = r + Vector((-hw, -0.004, 0)); b = r + Vector((hw, -0.004, 0))
            C.sweep(bm, [a, (a + b)/2 + Vector((0, -0.005, 0)), b], 0.0042, nseg=5, up=(0, -1, 0), mi=3)
            if i + 1 < len(rows):
                nx = rows[i+1]
                for s2 in (-1, 1):
                    C.sweep(bm, [r + Vector((s2*hw, -0.005, 0)), (r + nx)/2 + Vector((0, -0.009, 0)), nx + Vector((-s2*hw, -0.005, 0))], 0.0035, nseg=4, up=(0, -1, 0), mi=3)
            for s2 in (-1, 1):
                C.ellipsoid(bm, r + Vector((s2*(hw + 0.005), -0.002, 0)), (0.0065, 0.005, 0.0065), mi=4, u=6, v=4)
        o = C.finish("CS2_Boot_" + side, bm, [M("boot"), M("bootD"), M("sole"), M("lace"), M("brass")])
        calf, foot = "CC_Base_%s_Calf" % side, "CC_Base_%s_Foot" % side
        def bl(c):
            t = max(0.0, min(1.0, (c.z - 0.085)/0.06))
            if c.y < -0.05: t = 0.0 if c.z < 0.16 else t
            return [(calf, t), (foot, 1 - t)]
        C.skin_rigid(o, None, blend=bl); out += len(o.data.polygons)
    return out

# ---------------------------------------------------------------- belt, pouches, rope
def build_belt():
    bvh = C.bvh_of("CS2_Trousers"); bm = bmesh.new(); zb = 0.982; cen = (0, 0.012, zb)
    C.band(bm, bvh, cen, (0, 0, 1), 0.040, 0.008, offset=0.001, n=44, mi=0, taper=0.004, outer=True)
    f = C.ray_in(bvh, cen, (0, -1, 0))
    d0 = C.tag_new(bm)
    for dx, dz, hu, hv, hn in ((0, 0.021, 0.030, 0.005, 0.0050), (0, -0.021, 0.030, 0.005, 0.0050), (-0.026, 0, 0.005, 0.0235, 0.0040), (0.026, 0, 0.005, 0.0235, 0.0040)):
        C.box(bm, f + Vector((dx, -0.014, dz)), (1, 0, 0), (0, 0, 1), (0, -1, 0), hu, hv, hn, bevel=0.0015, seg=1)
    C.box(bm, f + Vector((0.006, -0.016, 0)), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.018, 0.003, 0.003, bevel=0.001, seg=1)
    d0(1)
    for a in (35, 100, 180, 260, 325):       # belt loops
        d = Vector((math.sin(math.radians(a)), -math.cos(math.radians(a)), 0)); h = C.ray_in(bvh, cen, d)
        if h is not None:
            d1 = C.tag_new(bm); C.box(bm, h + d*0.011, d.cross(Vector((0, 0, 1))), (0, 0, 1), d, 0.007, 0.027, 0.004, bevel=0.002, seg=1); d1(2)
    o = C.finish("CS2_Belt", bm, [M("belt"), M("brass"), M("trouser")]); C.skin_near(o)
    n = len(o.data.polygons)
    # pouches on the character's right (-x): big double pouch front-right, single pouch back-right
    def pouch(name, ang, zc, hu, hv, hn, flap=0.45, strap=True):
        bm = bmesh.new(); d = Vector((math.sin(math.radians(ang)), -math.cos(math.radians(ang)), 0)); h = C.ray_in(bvh, (0, 0.012, zc + hv*0.5), d)
        hb = C.ray_in(bvh, cen, d); u = d.cross(Vector((0, 0, 1))).normalized(); zax = Vector((0, 0, 1))
        base = Vector((hb.x, hb.y, zc)) + d*(hn + 0.004)
        C.box(bm, base, u, zax, d, hu, hv, hn, bevel=0.010, taper=0.92)
        d1 = C.tag_new(bm); C.box(bm, base + zax*(hv*(1 - flap) + 0.004) + d*0.005, u, zax, d, hu + 0.003, hv*flap, hn + 0.003, bevel=0.008); d1(1)
        d2 = C.tag_new(bm); C.box(bm, base + zax*(hv*(1 - 2*flap) + 0.004) + d*(hn + 0.006), u, zax, d, 0.009, 0.012, 0.004, bevel=0.002, seg=1); d2(2)
        if strap:
            d3 = C.tag_new(bm); C.box(bm, Vector((hb.x, hb.y, (zb + zc + hv)/2)) + d*0.012, u, zax, d, hu*0.55, (zb - zc - hv)/2 + 0.02, 0.005, bevel=0.002, seg=1); d3(1)
        o = C.finish(name, bm, [M("pouch"), M("pouchD"), M("brass")]); C.skin_rigid(o, "CC_Base_Pelvis"); return len(o.data.polygons)
    n += pouch("CS2_Pouch_FR1", -48, 0.880, 0.052, 0.066, 0.028)
    n += pouch("CS2_Pouch_FR2", -92, 0.895, 0.040, 0.052, 0.024)
    n += pouch("CS2_Pouch_BR", -142, 0.900, 0.044, 0.056, 0.024)
    # rope coil on the character's left (+x) hanging from a carabiner
    bm = bmesh.new(); ang = 104; d = Vector((math.sin(math.radians(ang)), -math.cos(math.radians(ang)), 0)); hb = C.ray_in(bvh, cen, d)
    u = d.cross(Vector((0, 0, 1))).normalized(); zax = Vector((0, 0, 1)); top = Vector((hb.x, hb.y, zb - 0.045)) + d*0.022
    A, B = 0.062, 0.115
    for k, (sa, sb, off, ph) in enumerate(((1.0, 1.0, 0.0, 0.0), (0.86, 0.93, 0.012, 0.06), (0.93, 1.05, -0.010, -0.05), (0.76, 0.86, 0.020, 0.03), (1.05, 0.97, 0.006, 0.0))):
        pts = []
        for i in range(30):
            t = 2*math.pi*(i + 0.5)/30
            xx = A*sa*math.sin(t)*abs(math.sin(t/2))**0.7 + ph*B*(1 - math.cos(t))/2; zz = -B*sb*(1 - math.cos(t))
            # hang against the hip: lean the coil in toward the leg lower down
            pts.append(top + u*xx + zax*zz + d*(off + 0.010*math.sin(t)**2))
        C.sweep(bm, pts, 0.0085, nseg=6, cap=False, closed=True, mi=k % 2)
    wc = top + zax*(-0.028)
    for j in range(4):
        c2 = wc + zax*(-0.009*j)
        C.sweep(bm, [c2 + (u*math.cos(a) + d*math.sin(a))*(0.021 + 0.004*j) for a in [2*math.pi*i/10 for i in range(10)]], 0.006, nseg=5, cap=False, closed=True, mi=0)
    # carabiner: belt -> coil
    cc = top + zax*0.018 + d*0.004
    C.sweep(bm, [cc + (u*math.cos(a)*0.015 + zax*math.sin(a)*0.030) for a in [2*math.pi*i/14 for i in range(14)]], 0.0038, nseg=5, cap=False, closed=True, mi=2)
    o = C.finish("CS2_Rope", bm, [M("rope"), M("ropeD"), M("steel")]); C.skin_rigid(o, "CC_Base_Pelvis"); n += len(o.data.polygons)
    return n

# ---------------------------------------------------------------- hat
HAT = dict(c=(0.0, 0.016, 1.650), tilt=-11.0, rx=0.098, ry=0.116, brx=0.190, bry=0.206, h=0.104)
def hat_xform():
    return Matrix.Translation(Vector(HAT["c"])) @ Matrix.Rotation(math.radians(HAT["tilt"]), 4, 'X')
def build_hat(nseg=32):
    bm = bmesh.new(); Mx = hat_xform(); H = HAT["h"]
    # profile: (radius factor for crown or brim t, height, kind, material)
    prof = [("b", 0.02, -0.004, 0), ("b", 1.0, -0.005, 0), ("b", 1.02, 0.000, 0), ("b", 1.0, 0.004, 0), ("b", 0.02, 0.004, 0),
            ("c", 1.000, 0.004, 1), ("c", 1.012, 0.008, 1), ("c", 1.008, 0.028, 1), ("c", 0.985, 0.030, 0),
            ("c", 0.940, H*0.55, 0), ("c", 0.870, H*0.84, 0), ("c", 0.780, H*0.96, 0), ("c", 0.620, H*1.0, 0),
            ("c", 0.400, H*0.90, 0), ("c", 0.180, H*0.80, 0)]
    rings = []
    for kind, r, h, mi in prof:
        ring = []
        for k in range(nseg):
            a = 2*math.pi*k/nseg; ca, sa = math.cos(a), math.sin(a)      # a = 0 -> +x, 90deg -> +y (back), 270 -> front
            front = max(0.0, -sa)
            if kind == "b":
                rx = HAT["rx"] + (HAT["brx"] - HAT["rx"])*r; ry = HAT["ry"] + (HAT["bry"] - HAT["ry"])*r
                z = h + 0.004*(ca*ca)*r*r - 0.020*(sa*sa)*r*r - 0.010*r*r + 0.010*r
                p = Vector((rx*ca, ry*sa, z))
            else:
                hf = max(0.0, (h - 0.03)/(H - 0.03))
                pinch = 1.0 - 0.30*front**3*hf - 0.10*abs(ca)**2*hf*(1 if sa < 0.2 else 0.3)
                rx = HAT["rx"]*r*(1.0 - 0.10*hf*front); ry = HAT["ry"]*r*pinch
                p = Vector((rx*ca, ry*sa + 0.012*hf, h + 0.006*hf*sa))
            ring.append(bm.verts.new(Mx @ p))
        rings.append((ring, mi))
    for i in range(len(rings) - 1):
        A, mi = rings[i]; B, mi2 = rings[i+1]
        for k in range(nseg):
            f = bm.faces.new((A[k], A[(k+1) % nseg], B[(k+1) % nseg], B[k])); f.material_index = 1 if (mi == 1 and mi2 == 1) else 0
    last = rings[-1][0]; cen = bm.verts.new(Mx @ Vector((0, 0.012 + 0.0, H*0.76)))
    for k in range(nseg): bm.faces.new((last[k], last[(k+1) % nseg], cen))
    o = C.finish("CS2_Hat", bm, [M("hat"), M("hatband")]); C.skin_rigid(o, "CC_Base_Head")
    return len(o.data.polygons)

STEPS = ["build_facepaint", "build_body", "build_eyes", "build_top", "build_jacket", "build_trousers", "build_gloves", "build_boots", "build_belt", "build_hat"]
def build_all(only=None):
    r = {}
    for nme in STEPS:
        if only and nme not in only: continue
        r[nme] = globals()[nme]()
    return r
