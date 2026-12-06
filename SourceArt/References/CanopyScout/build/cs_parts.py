# Canopy Scout parts: garments and accessories fitted on the unchanged CC4 base (JAM-014 rework).
import bpy, bmesh, math, importlib
import numpy as np
from mathutils import Vector, Matrix
import cs_core as C
importlib.reload(C)

PAL = dict(skin="#ba805e", nail="#c99578", hairP="#35202b", hairP2="#422935", hairD="#1c1418", shirt="#e9dfb6", shirtcuff="#cbbf95",
           orange="#c4622b", green="#56824a", greenD="#4a7341", strap="#3a2434", belt="#3a2434", underbelt="#3d3b24",
           gold="#e0b04a", teal="#2e8f88", wicker="#c9a153", wickerD="#b98f45", rope="#c89b56", trouser="#72662a", pocket="#877b35",
           boot="#8f4424", bootcuff="#a85a34", toecap="#b96a3c", tongue="#7c3a20", sole="#34202a", lace="#ead58c", glove="#3b2536",
           cuffR="#3b3a22", trimR="#b89a4c", cuffL="#b5532b", trimL="#e0b04a", white="#f3f0ea", leaf="#93c04c", button="#e0b04a")
def M(k, **kw): return C.mat("CS_" + k, PAL[k], **kw)

SHIRT_SMOOTH = 12
SLEEVE = 0.205   # sleeve length along the upper arm from the shoulder joint (m)
def armax(side):
    s, e = C.bone("CC_Base_%s_Upperarm" % side)[0], C.bone("CC_Base_%s_Forearm" % side)[0]
    return s, (e - s).normalized(), (e - s).length
def arm_param(side):
    s, d, L = armax(side); return (C.co() - np.array(s)) @ np.array(d)

def masks():
    co = C.co(); z = co[:, 2]; x = co[:, 0]
    torso = C.region("torso") > 0.5; leg = C.region("leg") > 0.5; head = C.region("head") > 0.5
    armL = C.region("arm", "L") > 0.5; armR = C.region("arm", "R") > 0.5
    sL = arm_param("L"); sR = arm_param("R")
    neck = head | ((z > 1.452) & (np.abs(x) < 0.08))
    return dict(co=co, z=z, x=x, torso=torso, leg=leg, head=head, armL=armL, armR=armR, sL=sL, sR=sR, neck=neck)

def build_body():
    m = masks(); z = m["z"]
    cover = m["leg"] | (m["torso"] & (z < 1.415) ) | (m["armL"] & (m["sL"] < SLEEVE - 0.03)) | (m["armR"] & (m["sR"] < SLEEVE - 0.03))
    cover |= (~m["neck"]) & (m["torso"]) & (z < 1.44) & (np.abs(m["x"]) > 0.085)
    cover |= (z < 0.40)
    bm = bmesh.new(); bm.from_mesh(C.src().data)
    lash = [i for i, mm in enumerate(C.src().data.materials) if "Eyelash" in mm.name]
    dele = [f for f in bm.faces if f.material_index in lash or all(cover[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=dele, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    remap = {}
    for i, mm in enumerate(C.src().data.materials): remap[i] = 0 if "Head" in mm.name else (2 if "Nail" in mm.name else 1)
    for f in bm.faces: f.material_index = remap[f.material_index]
    head = C.mat("CS_SkinHead", PAL["skin"], rough=0.75)
    nt = head.node_tree
    if not any(n.type == 'TEX_IMAGE' for n in nt.nodes):
        b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        t = nt.nodes.new("ShaderNodeTexImage"); uv = nt.nodes.new("ShaderNodeUVMap"); uv.uv_map = "Channel0"
        img = bpy.data.images.get("T_CS_FacePaint_1024.png") or bpy.data.images.load("//../Textures/CanopyScout/T_CS_FacePaint_1024.png")
        t.image = img; nt.links.new(uv.outputs[0], t.inputs[0]); nt.links.new(t.outputs[0], b.inputs["Base Color"])
    o = C.finish("CS_Body", bm, [head, M("skin", rough=0.75), M("nail", rough=0.6)], recalc=False)
    return len(o.data.polygons)

def build_eyes():
    e = bpy.data.objects["Eye"]; bm = bmesh.new(); bm.from_mesh(e.data)
    corn = [i for i, mm in enumerate(e.data.materials) if "Cornea" in mm.name]
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in corn], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    for f in bm.faces: f.material_index = 0
    pole = min((v.co for v in bm.verts if v.co.x > 0), key=lambda c: c.y).copy()
    m = bpy.data.materials.get("CS_Eye") or bpy.data.materials.new("CS_Eye"); m.use_nodes = True; nt = m.node_tree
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
    el = ramp.color_ramp.elements; el[0].position = 0; el[0].color = C.srgb("#160d0a"); el[1].position = 0.0036/0.02; el[1].color = C.srgb("#8c5220")
    a = el.new(0.0078/0.02); a.color = C.srgb("#3a2012"); a2 = el.new(0.0088/0.02); a2.color = C.srgb(PAL["white"])
    nt.links.new(mp.outputs[0], ramp.inputs[0]); nt.links.new(ramp.outputs[0], b.inputs["Base Color"])
    o = C.finish("CS_Eyes", bm, [m], recalc=False)
    return tuple(pole)

TORSO_A = [(0.90, 0.205), (0.955, 0.215), (1.03, 0.188), (1.10, 0.192), (1.25, 0.195), (1.36, 0.195), (1.46, 0.15)]   # half width by height
TORSO_F = [(0.90, 0.135), (0.955, 0.150), (1.03, 0.128), (1.10, 0.140), (1.22, 0.160), (1.33, 0.166), (1.40, 0.140), (1.46, 0.07)]    # front depth from axis
TORSO_B = [(0.90, 0.14), (0.955, 0.15), (1.03, 0.118), (1.10, 0.118), (1.30, 0.125), (1.40, 0.11), (1.46, 0.08)]     # back depth from axis
def _ip(tab, z): return float(np.interp(z, [t[0] for t in tab], [t[1] for t in tab]))
def barrel(bm, extra=0.0, zmin=0.0, zmax=9.0):
    """Loose, boxy cloth: push torso verts out to a superellipse section so the body shape does not read through."""
    for v in bm.verts:
        c = v.co
        if not (zmin < c.z < zmax): continue
        yc = 0.01; dx = c.x; dy = c.y - yc; r = math.hypot(dx, dy)
        if r < 1e-4: continue
        a = _ip(TORSO_A, c.z) + extra; b = (_ip(TORSO_F, c.z) if dy < 0 else _ip(TORSO_B, c.z)) + extra
        ct = abs(dx)/r; st = abs(dy)/r; R = ((ct/a)**2.6 + (st/b)**2.6)**(-1/2.6)
        fade = 1.0 - max(0.0, min(1.0, (abs(c.x) - 0.165)/0.04)) if c.z > 1.2 else 1.0
        if R > r: v.co.x += dx/r*(R - r)*fade; v.co.y += dy/r*(R - r)*fade

def legs_tube(bm):
    hip = {sd: C.bone("CC_Base_%s_Thigh" % sd)[0] for sd in "LR"}; knee = {sd: C.bone("CC_Base_%s_Calf" % sd)[0] for sd in "LR"}; ank = {sd: C.bone("CC_Base_%s_Foot" % sd)[0] for sd in "LR"}
    for v in bm.verts:
        c = v.co; sd = "L" if c.x > 0 else "R"
        if c.z < 0.93:
            if c.z > knee[sd].z: t = (c.z - knee[sd].z)/(hip[sd].z - knee[sd].z); ax = knee[sd].lerp(hip[sd], min(1.0, t))
            else: t = (c.z - ank[sd].z)/(knee[sd].z - ank[sd].z); ax = ank[sd].lerp(knee[sd], t)
            R = float(np.interp(c.z, [0.36, 0.5, 0.86, 0.93], [0.080, 0.086, 0.102, 0.102]))
            dx = c.x - ax.x; dy = c.y - ax.y; r = math.hypot(dx, dy)
            if r > 1e-4 and R > r:
                nx = ax.x + dx/r*R; ny = ax.y + dy/r*R
                if (nx > 0) != (c.x > 0) or abs(nx) < 0.004: nx = 0.004 if c.x > 0 else -0.004
                w = 1.0 - max(0.0, min(1.0, (c.z - 0.86)/0.07))
                v.co.x = c.x + (nx - c.x)*w; v.co.y = c.y + (ny - c.y)*w
    barrel(bm, -0.016, zmin=0.84)
    for _ in range(8):
        zone = [v for v in bm.verts if abs(v.co.x) < 0.06 and 0.74 < v.co.z < 0.97 and not v.is_boundary]
        bmesh.ops.smooth_vert(bm, verts=zone, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)

def build_shirt():
    m = masks(); z = m["z"]; x = m["x"]
    mask = ((m["torso"] & ~m["neck"]) | (m["armL"] & (m["sL"] < SLEEVE + 0.04)) | (m["armR"] & (m["sR"] < SLEEVE + 0.04))) & (z > 0.89)
    bis = [((0, 0, 0.948), (0, 0, -1), None)]
    for side, sg in (("L", 1), ("R", -1)):
        s, d, L = armax(side); bis.append((s + d*SLEEVE, d, (lambda c, sg=sg: c.x*sg > 0.165)))
    sax = {sd: armax(sd) for sd in "LR"}
    def off(c):
        o = 0.026
        if c.z < 1.03: o += (1.03 - c.z)*0.22
        for sd, sg in (("L", 1), ("R", -1)):
            if c.x*sg > 0.15:
                s, d, L = sax[sd]; t = max(0.0, min(1.0, (c - s).dot(d)/SLEEVE))
                o += 0.036*math.sin(math.pi*min(1.0, t*1.1))**0.7 * min(1.0, (c.x*sg - 0.15)/0.03)
        return o
    o = C.shell("CS_Shirt", mask, off, [M("shirt")], smooth_iters=SHIRT_SMOOTH, bisects=bis, post=lambda bm: barrel(bm, 0.0))
    return len(o.data.polygons)

def build_trousers():
    m = masks(); z = m["z"]
    mask = (m["leg"] | (m["torso"] & (z < 1.09))) & (z > 0.32)
    bis = [((0, 0, 0.355), (0, 0, -1), None), ((0, 0, 1.065), (0, 0, 1), None)]
    def off(c): return 0.024 + 0.008*max(0.0, min(1.0, (c.z - 0.5)/0.3))
    o = C.shell("CS_Trousers", mask, off, [M("trouser")], smooth_iters=6, bisects=bis, post=legs_tube)
    return len(o.data.polygons)

def build_gloves():
    W = C.weights(); n = 0
    for side in "LR":
        w = W["CC_Base_%s_Hand" % side].copy()
        for f in C.FING:
            w += W["CC_Base_%s_%s1" % (side, f)]
        mask = w > 0.5
        o = C.shell("CS_Glove_" + side, mask, 0.0035, [M("glove")]); n += len(o.data.polygons)
    return n

def build_boots():
    out = 0
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); x0 = 0.182*sg; knee = C.bone("CC_Base_%s_Calf" % side)[0]; ank = C.bone("CC_Base_%s_Foot" % side)[0]
        def legc(zz):
            t = (zz - ank.z)/(knee.z - ank.z); return Vector((ank.x + (knee.x - ank.x)*t, ank.y + (knee.y - ank.y)*t + 0.004, zz))
        # shaft (0), cuff (1), foot (0), toe cap (2), sole (3), laces (4), eyelets (5), knot (6)
        zs = [0.385, 0.33, 0.26, 0.19, 0.12, 0.07]
        C.sweep(bm, [legc(q) for q in zs], [0.078, 0.076, 0.073, 0.070, 0.068, 0.062], [0.082, 0.080, 0.077, 0.074, 0.072, 0.066], nseg=14, up=(0, -1, 0), mi=0)
        C.sweep(bm, [legc(q) for q in (0.392, 0.385, 0.352, 0.345)], [0.080, 0.088, 0.088, 0.080], [0.084, 0.092, 0.092, 0.084], nseg=14, up=(0, -1, 0), mi=1)
        ys = [0.105, 0.085, 0.04, -0.02, -0.08, -0.14, -0.19, -0.212]
        rx = [0.040, 0.058, 0.064, 0.066, 0.068, 0.068, 0.058, 0.030]
        ry = [0.040, 0.062, 0.075, 0.072, 0.058, 0.050, 0.044, 0.024]
        ft = 0.004
        C.sweep(bm, [Vector((x0 + ft*sg*(0.1 - y)/0.3, y, 0.042 + r)) for y, r in zip(ys, ry)], rx, ry, nseg=12, up=(0, 0, 1), mi=0)
        C.ellipsoid(bm, (x0 + 0.004*sg, -0.168, 0.093), (0.071, 0.058, 0.054), mi=2, u=12, v=8)
        C.sweep(bm, [Vector((x0 + ft*sg*(0.1 - y)/0.3, y, 0.026)) for y in ys], [r + 0.008 for r in rx], [0.026]*len(ys), nseg=12, up=(0, 0, 1), mi=3)
        # laces: rows down the front of the shaft, then over the instep
        def front(zz): c = legc(zz); return Vector((c.x, c.y - (0.082 - (0.385 - zz)*0.04) - 0.002, zz))
        rows = [front(0.325), front(0.29), front(0.255), front(0.22), front(0.185), Vector((x0, -0.082, 0.158)), Vector((x0, -0.108, 0.148))]
        hw = 0.024
        C.sweep(bm, [rows[0] + Vector((0, -0.001, 0.02))] + rows + [rows[-1] + Vector((0, -0.02, -0.006))], 0.02, 0.006, nseg=6, up=(0, -1, 0), mi=7)
        for i, r in enumerate(rows):
            a = r + Vector((-hw, -0.004, 0)); b = r + Vector((hw, -0.004, 0))
            C.sweep(bm, [a, (a + b)/2 + Vector((0, -0.006, 0)), b], 0.0055, nseg=5, up=(0, -1, 0), mi=4)
            if i + 1 < len(rows):
                nx = rows[i+1]
                for s2 in (-1, 1):
                    C.sweep(bm, [r + Vector((s2*hw, -0.006, 0)), (r + nx)/2 + Vector((0, -0.011, 0)), nx + Vector((-s2*hw, -0.006, 0))], 0.0045, nseg=4, up=(0, -1, 0), mi=4)
            for s2 in (-1, 1):
                C.ellipsoid(bm, r + Vector((s2*(hw + 0.006), -0.002, 0)), (0.008, 0.006, 0.008), mi=5, u=6, v=4)
        k = front(0.352) + Vector((0, -0.006, 0))
        C.ellipsoid(bm, k, (0.014, 0.011, 0.012), mi=6, u=8, v=6)
        for s2 in (-1, 1): C.ellipsoid(bm, k + Vector((s2*0.02, 0, 0.002)), (0.016, 0.009, 0.011), mi=6, u=8, v=6)
        o = C.finish("CS_Boot_" + side, bm, [M("boot"), M("bootcuff"), M("toecap"), M("sole", rough=0.9), M("lace"), M("gold", rough=0.4, metal=0.6), M("strap"), M("tongue")])
        calf, foot = "CC_Base_%s_Calf" % side, "CC_Base_%s_Foot" % side
        def bl(c):
            t = max(0.0, min(1.0, (c.z - 0.105)/0.07))
            if c.y < -0.07: t = 0.0 if c.z < 0.2 else t
            return [(calf, t), (foot, 1 - t)]
        C.skin_rigid(o, None, blend=bl); out += len(o.data.polygons)
    return out

# ---------------------------------------------------------------- hair
HC = Vector((0, 0.02, 1.67))
def on_head(p, lift):
    p = Vector(p); lift = lift + 0.012*max(0.0, min(1.0, (p.z - 1.70)/0.08)); d = (p - HC).normalized(); hit = C.ray_out(C.bvh_src(), HC, d, 0.5)
    return (hit if hit is not None else p) + d*lift

def hairline(y):
    return float(np.interp(y, [-0.13, -0.085, -0.04, 0.0, 0.035, 0.06, 0.16], [1.74, 1.725, 1.69, 1.665, 1.66, 1.58, 1.555]))

def build_hair():
    m = masks(); co = m["co"]; n = len(co)
    head = C.region("head") > 0.5
    ear = (np.abs(co[:, 0]) > 0.116) & (co[:, 2] < 1.668)
    capm = np.array([head[i] and (not ear[i]) and co[i, 2] > hairline(co[i, 1]) for i in range(n)])
    def edge_smooth(bm):
        for _ in range(6):
            new = {}
            for v in bm.verts:
                if v.is_boundary:
                    nb = [e.other_vert(v).co for e in v.link_edges if e.is_boundary]
                    if len(nb) == 2: new[v] = (v.co*2 + nb[0] + nb[1])/4
            for v, c2 in new.items(): v.co = c2
    C.shell("CS_HairCap", capm, 0.006, [M("hairD", rough=0.6)], post=edge_smooth)
    plm = np.array([head[i] and (not ear[i]) and co[i, 2] > (1.725 - 0.30*co[i, 0]*(1 if co[i, 1] > 0.0 else 0.0) + (0.0 if co[i, 1] > -0.05 else 0.012)) for i in range(n)])
    bm = bmesh.new()
    mats = [M("hairP", rough=0.55), M("hairP2", rough=0.55), M("orange"), M("hairD", rough=0.6)]
    def strand(ctrl, lifts, w, th, mi=0, prof=(0.45, 0.9, 1.0, 0.85, 0.5, 0.12), tprof=(0.6, 1.0, 1.0, 0.8, 0.5, 0.15), nseg=8, res=5):
        pts = [on_head(p, l) for p, l in zip(ctrl, lifts)]; path = C.cr(pts, res)
        C.sweep(bm, path, [w*q for q in prof], [th*q for q in tprof], nseg=nseg, upc=HC, mi=mi)
    for sg in (-1, 1):
        long = sg < 0
        # fringe sweeping from the parting across the forehead to the temple/cheek
        strand([(0.0, -0.09, 1.78), (sg*0.05, -0.125, 1.74), (sg*0.085, -0.12, 1.69), (sg*0.10, -0.105, 1.645 if long else 1.665)], [0.03, 0.034, 0.026, 0.012], 0.034, 0.016, mi=0)
        strand([(sg*0.004, -0.065, 1.80), (sg*0.07, -0.095, 1.77), (sg*0.112, -0.075, 1.70), (sg*0.124, -0.058, 1.63), (sg*0.118, -0.06, 1.585 if long else 1.605)], [0.04, 0.04, 0.03, 0.02, 0.012], 0.036, 0.018, mi=1)
        strand([(sg*0.03, -0.085, 1.775), (sg*0.062, -0.118, 1.735), (sg*0.092, -0.112, 1.675)], [0.036, 0.04, 0.02], 0.024, 0.014, mi=1)
        # side lobes
        strand([(sg*0.008, -0.03, 1.80), (sg*0.08, -0.05, 1.79), (sg*0.13, -0.03, 1.73), (sg*0.14, -0.015, 1.665)], [0.045, 0.058, 0.06, 0.03], 0.042, 0.026, mi=0)
        strand([(sg*0.008, 0.0, 1.80), (sg*0.09, -0.01, 1.80), (sg*0.145, 0.012, 1.74), (sg*0.14, 0.035, 1.68)], [0.048, 0.064, 0.066, 0.034], 0.044, 0.028, mi=1)
        strand([(sg*0.01, 0.03, 1.80), (sg*0.09, 0.03, 1.80), (sg*0.14, 0.045, 1.745), (sg*0.13, 0.07, 1.69)], [0.048, 0.06, 0.058, 0.03], 0.042, 0.026, mi=0)
        C.ellipsoid(bm, on_head((sg*0.12, 0.01, 1.735), 0.012), (0.05, 0.078, 0.062), mi=0, u=12, v=8)
    root = Vector((0.072, 0.142, 1.665))
    starts = [(-0.125, 0.05, 1.75), (-0.085, 0.06, 1.79), (-0.035, 0.06, 1.80), (0.02, 0.055, 1.80), (0.07, 0.05, 1.79), (0.115, 0.05, 1.75), (-0.11, 0.10, 1.72), (-0.03, 0.12, 1.75)]
    for i, s0 in enumerate(starts):
        s0 = Vector(s0); mid = (s0 + root)/2 + Vector((0, 0.03, 0.02)); q1 = s0.lerp(mid, 0.5); q2 = mid.lerp(root, 0.6)
        strand([s0, q1, mid, q2, root], [0.045, 0.05, 0.045, 0.034, 0.02], 0.036, 0.022, mi=i % 2, prof=(0.6, 1.0, 1.0, 0.9, 0.7, 0.4), tprof=(0.7, 1, 1, 0.9, 0.7, 0.5))
    # plum base volume under the strands (shell of the upper scalp)
    o_base = C.shell("CS_HairBase", plm, 0.03, [M("hairP", rough=0.55)], smooth_iters=2)
    # twisted rope braid, char's left, hanging behind the shoulder
    ctrl = [root + Vector((0, 0.012, 0.0)), Vector((0.108, 0.165, 1.60)), Vector((0.118, 0.158, 1.53)), Vector((0.112, 0.150, 1.465))]
    path = C.cr(ctrl, 10); N = len(path); turns = 3.6
    for k in range(2):
        pts = []; rr = []
        for i, p in enumerate(path):
            t = i/(N-1); tan = (path[min(i+1, N-1)] - path[max(i-1, 0)]).normalized()
            a = tan.cross(Vector((0, 1, 0))).normalized(); b = tan.cross(a)
            ph = 2*math.pi*turns*t + k*math.pi; sc = 1.0 - 0.35*t
            pts.append(p + (a*math.cos(ph) + b*math.sin(ph))*0.013*sc); rr.append(0.021*sc)
        C.sweep(bm, pts, rr, nseg=7, mi=k)
    C.sweep(bm, [path[-1] + Vector((0, 0, 0.012)), path[-1] + Vector((0, 0, -0.012))], 0.021, nseg=10, mi=2)
    tail = C.cr([path[-1] + Vector((0, 0, -0.01)), Vector((0.106, 0.158, 1.42)), Vector((0.098, 0.168, 1.375))], 4)
    C.sweep(bm, tail, [0.014, 0.02, 0.018, 0.006], [0.012, 0.016, 0.014, 0.005], nseg=7, mi=0)
    o = C.finish("CS_Hair", bm, mats); C.skin_rigid(o, "CC_Base_Head")
    return len(o.data.polygons)

def build_earrings():
    co = C.co(); head = C.region("head") > 0.5; bm = bmesh.new()
    for sg in (-1, 1):
        idx = np.where(head & (co[:, 0]*sg > 0.112) & (co[:, 2] < 1.66) & (co[:, 2] > 1.5))[0]
        low = co[idx[np.argmin(co[idx, 2])]]; lobe = Vector((float(low[0]), float(low[1]), float(low[2]))) + Vector((sg*0.004, -0.004, 0.006))
        C.ellipsoid(bm, lobe, (0.008, 0.008, 0.008), mi=0, u=8, v=6)
        c = lobe + Vector((0, 0, -0.02))
        vs = [c + Vector((0, 0, 0.012)), c + Vector((0, -0.007, 0.002)), c + Vector((0, 0, -0.015)), c + Vector((0, 0.007, 0.002)), c + Vector((sg*0.004, 0, 0)), c + Vector((-sg*0.004, 0, 0))]
        V = [bm.verts.new(v) for v in vs]
        for a, b2 in ((0, 1), (1, 2), (2, 3), (3, 0)):
            for sd in (4, 5):
                f = bm.faces.new((V[a], V[b2], V[sd])); f.material_index = 1
    o = C.finish("CS_Earrings", bm, [M("gold", rough=0.4, metal=0.6), M("leaf", rough=0.6)], smooth=False); C.skin_rigid(o, "CC_Base_Head")
    return len(o.data.polygons)

# ---------------------------------------------------------------- accessories
def build_yoke_cape():
    m = masks(); z = m["z"]
    mask = (m["torso"] & ~m["neck"]) & (z > 1.33) & (m["co"][:, 1] > -0.07)
    bis = [((0, 0, 1.36), (0, 0, -1), None), ((0.172, 0, 0), (1, 0, 0), None), ((-0.172, 0, 0), (-1, 0, 0), None), ((0, -0.035, 0), (0, -1, 0), None)]
    C.shell("CS_Yoke", mask, 0.034, [M("green")], smooth_iters=SHIRT_SMOOTH, bisects=bis, post=lambda bm: barrel(bm, 0.008))
    # collar ring
    bm = bmesh.new()
    zs = [1.415, 1.425, 1.492, 1.498, 1.492, 1.43]; rx = [0.094, 0.099, 0.090, 0.086, 0.080, 0.082]; ry = [0.098, 0.103, 0.094, 0.090, 0.084, 0.086]
    C.sweep(bm, [Vector((0, 0.012 + (q - 1.42)*0.12, q)) for q in zs], rx, ry, nseg=20, up=(0, -1, 0), cap=False, mi=0)
    o = C.finish("CS_Collar", bm, [M("greenD")]); C.skin_near(o)
    # capelet: draped grid behind the back
    bvh = C.bvh_src(); bsh = C.bvh_of('CS_Shirt', 'CS_Trousers'); bm = bmesh.new(); NU, NV = 25, 16; grid = []
    Y = np.zeros((NV, NU)); X = np.zeros((NV, NU)); Z = np.zeros((NV, NU))
    for j in range(NV):
        v = j/(NV-1)
        for i in range(NU):
            u = -1 + 2*i/(NU-1); x = u*(0.175 + 0.085*v**0.8); ztop = 1.452 - 0.045*abs(u)**1.5
            zig = 0.014*(1 if i % 2 else -1) + 0.012*math.sin(i*2.3) if j == NV-1 else 0.0
            zz = ztop - v*(ztop - (1.035 + 0.05*abs(u)**2)) + zig
            loc, nrm, idx, dist = bvh.ray_cast(Vector((x, 1.0, zz)), Vector((0, -1, 0)), 2.0)
            l2, n2, i2, d2 = bsh.ray_cast(Vector((x, 1.0, zz)), Vector((0, -1, 0)), 2.0)
            ys = [q.y for q in (loc, l2) if q is not None]
            X[j, i] = x; Z[j, i] = zz; Y[j, i] = (max(ys) if ys else np.nan)
    for j in range(NV):
        row = Y[j]; ok = ~np.isnan(row)
        row[~ok] = np.interp(np.where(~ok)[0], np.where(ok)[0], row[ok]) if ok.any() else 0.1
        mid = np.nanmax(row); row[:] = np.maximum(row, mid - 0.05)
    Ys = Y.copy()
    for _ in range(4):
        P = np.pad(Ys, 1, mode='edge'); Ys = (P[:-2, 1:-1] + P[2:, 1:-1] + P[1:-1, :-2] + P[1:-1, 2:] + 2*P[1:-1, 1:-1])/6
    Ys = np.maximum(Ys, Y)
    for j in range(NV):
        v = j/(NV-1); r = []
        for i in range(NU):
            u = -1 + 2*i/(NU-1)
            y = Ys[j, i] + 0.014 + 0.05*v - 0.05*max(0.0, abs(u) - 0.75)*(0.3 + v) + 0.006*math.sin(i*1.9)*v
            r.append(bm.verts.new((X[j, i], y, Z[j, i])))
        grid.append(r)
    for j in range(NV-1):
        for i in range(NU-1): bm.faces.new((grid[j][i], grid[j][i+1], grid[j+1][i+1], grid[j+1][i]))
    o = C.finish("CS_Cape", bm, [M("green")]); C.skin_near(o)
    md = o.modifiers.new("Solidify", 'SOLIDIFY'); md.thickness = 0.006; md.offset = -1
    o.modifiers.move(len(o.modifiers)-1, 0)
    return len(o.data.polygons)

def build_belts():
    bvh = C.bvh_of("CS_Shirt", "CS_Trousers"); bm = bmesh.new()
    C.band(bm, bvh, (0, 0.01, 1.04), (0, 0, 1), 0.046, 0.010, n=40, mi=0, taper=0.004, outer=True)
    C.band(bm, bvh, (0, 0.01, 1.004), (0, 0, 1), 0.03, 0.006, n=40, mi=1, taper=0.003, outer=True)
    f = C.ray_in(bvh, (0, 0.01, 1.04), (0, -1, 0))
    C.ellipsoid(bm, f + Vector((0, -0.012, 0)), (0.036, 0.012, 0.026), mi=2, u=12, v=8)
    # cross-body strap: char's left shoulder to right hip
    A = Vector((0.105, 0.0, 1.47)); B = Vector((-0.20, -0.02, 1.03)); nrm = (B - A).cross(Vector((0, 1, 0))).normalized()
    cen = (A + B)/2; cen.y = 0.01
    C.band(bm, bvh, cen, nrm, 0.044, 0.010, offset=0.002, n=48, mi=0, taper=0.005, blur=3, outer=True)
    # strap buckle on the chest
    d = (A - B).normalized(); pb = C.ray_in(bvh, cen, (d*0.55 + nrm.cross(d)*(1 if nrm.cross(d).y < 0 else -1)).normalized())
    if pb is not None:
        vs = C.ellipsoid(bm, pb + Vector((0, -0.012, 0)), (0.022, 0.008, 0.014), mi=2, u=8, v=6)
    o = C.finish("CS_Belts", bm, [M("belt", rough=0.6), M("underbelt"), M("gold", rough=0.4, metal=0.6)]); C.skin_near(o)
    return len(o.data.polygons)

def build_details():
    bvh = C.bvh_of("CS_Shirt"); bvy = bvh; bm = bmesh.new()
    # green bib: clean trapezoid over the chest, top tucked under the collar ring
    C.patch(bm, bvh, [(-0.07, -1, 1.445), (0.07, -1, 1.445), (0.168, -1, 1.368), (-0.168, -1, 1.368)], offset=0.011, cuts=4, mi=4)
    # orange lapels / placket under the bib
    C.patch(bm, bvh, [(-0.012, -1, 1.378), (-0.095, -1, 1.378), (-0.05, -1, 1.345), (-0.008, -1, 1.28)], offset=0.006, cuts=2, mi=0)
    C.patch(bm, bvh, [(0.085, -1, 1.378), (0.012, -1, 1.378), (0.008, -1, 1.29), (0.04, -1, 1.35)], offset=0.006, cuts=2, mi=0)
    # placket line + buttons
    C.patch(bm, bvh, [(-0.004, -1, 1.28), (0.004, -1, 1.28), (0.004, -1, 1.075), (-0.004, -1, 1.075)], offset=0.004, cuts=3, mi=3)
    for zz in (1.24, 1.185, 1.13):
        loc, n, i, dd = bvh.ray_cast(Vector((0.018, -1, zz)), Vector((0, 1, 0)), 3)
        if loc is not None: C.ellipsoid(bm, loc + Vector((0, -0.003, 0)), (0.008, 0.005, 0.008), mi=1, u=6, v=4)
    # brooch on the bib, char's right
    loc, n, i, dd = bvy.ray_cast(Vector((-0.112, -1, 1.398)), Vector((0, 1, 0)), 3)
    if loc is not None:
        C.ellipsoid(bm, loc + Vector((0, -0.015, 0)), (0.018, 0.007, 0.018), mi=1, u=10, v=6)
        C.ellipsoid(bm, loc + Vector((0, -0.020, 0)), (0.009, 0.005, 0.009), mi=2, u=8, v=4)
    o = C.finish("CS_ShirtDetails", bm, [M("orange"), M("gold", rough=0.4, metal=0.6), M("teal", rough=0.4), M("shirtcuff"), M("green")], recalc=False); C.skin_near(o)
    # sleeve cuffs, wrist cuffs
    bs = C.bvh_src(); n = len(o.data.polygons)
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); s, d, L = armax(side)
        C.band(bm, bs, s + d*(SLEEVE - 0.004), d, 0.034, 0.020, offset=0.004, n=20, mi=0, taper=0.008)
        e = C.bone("CC_Base_%s_Forearm" % side)[0]; w = C.bone("CC_Base_%s_Hand" % side)[0]; fd = (w - e).normalized(); FL = (w - e).length
        cc = e + fd*(FL*0.80)
        C.band(bm, bs, cc, fd, 0.08, 0.013, offset=0.004, n=18, mi=1 if side == "R" else 3)
        for q in (-0.04, 0.04):
            C.band(bm, bs, cc + fd*q, fd, 0.016, 0.019, offset=0.004, n=18, mi=2 if side == "R" else 4, taper=0.004)
        o2 = C.finish("CS_Cuffs_" + side, bm, [M("shirtcuff"), M("cuffR"), M("trimR"), M("cuffL"), M("trimL", rough=0.5, metal=0.3)]); C.skin_near(o2); n += len(o2.data.polygons)
    return n

def build_hipgear():
    bvh = C.bvh_of("CS_Shirt", "CS_Trousers"); n = 0
    # wicker pouch, char's right hip
    bm = bmesh.new(); hit = C.ray_in(bvh, (0, 0.01, 0.95), (-1, -0.2, 0)); cx = hit.x - 0.04; cy = hit.y
    prof = [(0.835, 0.02), (0.845, 0.05), (0.875, 0.07), (0.91, 0.08), (0.95, 0.08), (0.985, 0.07), (1.01, 0.058), (1.022, 0.05)]
    zs = []; rs = []; mis = []
    P = C.cr([Vector((r, 0, zz)) for zz, r in prof], 3)
    for i, pt in enumerate(P):
        zs.append(pt.z); rs.append(pt.x*(1.0 + (0.035 if i % 2 else -0.0)))
    rings, faces = C.sweep(bm, [Vector((cx, cy, q)) for q in zs], [r*0.85 for r in rs], rs, nseg=14, up=(0, -1, 0), mi=0)
    for k, f in enumerate(faces[:14*(len(zs)-1)]):
        f.material_index = (k // 14) % 2
    C.sweep(bm, [Vector((cx, cy, q)) for q in (1.02, 1.03, 1.05, 1.062)], [0.049, 0.058, 0.05, 0.02], [0.056, 0.066, 0.057, 0.024], nseg=14, up=(0, -1, 0), mi=1)
    C.ellipsoid(bm, (cx, cy, 1.066), (0.012, 0.012, 0.01), mi=0, u=8, v=4)
    # leather tab + stud on the front of the pouch
    C.sweep(bm, [Vector((cx + 0.01, cy - 0.074, 1.03)), Vector((cx + 0.01, cy - 0.086, 0.99)), Vector((cx + 0.01, cy - 0.083, 0.95))], 0.016, 0.005, nseg=6, up=(0, -1, 0), mi=2)
    C.ellipsoid(bm, (cx + 0.01, cy - 0.09, 0.965), (0.008, 0.006, 0.008), mi=3, u=6, v=4)
    o = C.finish("CS_Pouch", bm, [M("wicker"), M("wickerD"), M("strap"), M("gold", rough=0.4, metal=0.6)]); C.skin_rigid(o, "CC_Base_Pelvis"); n += len(o.data.polygons)
    # rope coil, char's left back hip
    bm = bmesh.new(); hb = C.ray_in(bvh, (0, 0.01, 0.97), (0.5, 1, 0)); cc = Vector((hb.x + 0.01, hb.y + 0.018, 0.955))
    ax = Vector((0.3, 1, 0)).normalized(); t1 = Vector((0, 0, 1)); t2 = ax.cross(t1).normalized()
    for k, (R, off) in enumerate(((0.088, 0.0), (0.079, 0.010), (0.070, 0.018), (0.084, 0.022))):
        c2 = cc + ax*off + Vector((0, 0, -0.004*k))
        pts = [c2 + (t1*math.cos(a) + t2*math.sin(a))*R for a in [2*math.pi*i/26 for i in range(26)]]
        C.sweep(bm, pts, 0.0105, nseg=6, cap=False, closed=True, mi=0)
    C.sweep(bm, [cc + Vector((0, 0, 0.10)) - ax*0.02, cc + Vector((0, 0, 0.066)) + ax*0.035, cc + Vector((0, 0, 0.05)) + ax*0.02], 0.012, 0.007, nseg=6, mi=1)
    o = C.finish("CS_Rope", bm, [M("rope"), M("orange")]); C.skin_rigid(o, "CC_Base_Pelvis"); n += len(o.data.polygons)
    # thigh cargo pockets
    bt = C.bvh_of("CS_Trousers")
    for side, sg in (("L", 1), ("R", -1)):
        bm = bmesh.new(); hip = C.bone("CC_Base_%s_Thigh" % side)[0]; knee = C.bone("CC_Base_%s_Calf" % side)[0]
        ax0 = knee.lerp(hip, 0.70); h = C.ray_out(bt, ax0, (sg, 0.05, 0))
        C.ellipsoid(bm, h + Vector((-sg*0.006, 0, -0.012)), (0.036, 0.062, 0.078), mi=0, u=10, v=8)
        C.ellipsoid(bm, h + Vector((-sg*0.002, 0, 0.045)), (0.039, 0.067, 0.034), mi=0, u=10, v=6)
        C.ellipsoid(bm, h + Vector((sg*0.036, -0.004, 0.035)), (0.006, 0.009, 0.009), mi=2, u=6, v=4)
        o = C.finish("CS_Pocket_" + side, bm, [M("pocket"), M("trouser"), M("gold", rough=0.4, metal=0.6)]); C.skin_rigid(o, "CC_Base_%s_ThighTwist01" % side); n += len(o.data.polygons)
    return n

def build_all():
    r = {}
    for f in (build_facepaint, build_body, build_eyes, build_shirt, build_trousers, build_gloves, build_boots, build_hair, build_earrings, build_yoke_cape, build_belts, build_details, build_hipgear):
        r[f.__name__] = f()
    return r


# ---------------------------------------------------------------- face paint (rasterised in the head UV from object-space shapes)
def _seg_dist(px, pz, pts):
    d = np.full(px.shape, 1e9, np.float32); tpar = np.zeros(px.shape, np.float32); n = len(pts) - 1
    for i in range(n):
        ax, az = pts[i]; bx, bz = pts[i+1]; vx, vz = bx - ax, bz - az; L2 = vx*vx + vz*vz
        t = np.clip(((px - ax)*vx + (pz - az)*vz)/L2, 0, 1); dd = np.hypot(px - (ax + t*vx), pz - (az + t*vz))
        better = dd < d; d = np.where(better, dd, d); tpar = np.where(better, (i + t)/n, tpar)
    return d, tpar
def _ss(e0, e1, x): t = np.clip((x - e0)/(e1 - e0), 0, 1); return t*t*(3 - 2*t)

FACE = dict(brow=[(0.013, 1.6515), (0.034, 1.6600), (0.056, 1.6605), (0.077, 1.6520)], brow_t=0.0056,
            lash=[(0.0255, 1.6235), (0.035, 1.6315), (0.047, 1.6345), (0.059, 1.6320), (0.067, 1.6275), (0.073, 1.6290)], lash_t=0.0017,
            lip=(1.5365, 0.027, 0.012), blush=(0.058, 1.583, 0.030, 0.021))
def build_facepaint(size=1024):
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
            inside = (w0 >= -0.6/1) & (w1 >= -0.6) & (w2 >= -0.6) if False else ((w0 >= -0.08) & (w1 >= -0.08) & (w2 >= -0.08))
            pp = w0[..., None]*P[0] + w1[..., None]*P[1] + w2[..., None]*P[2]
            sub = pos[y0:y1 + 1, x0:x1 + 1]; sh = hit[y0:y1 + 1, x0:x1 + 1]
            sub[inside] = pp[inside]; sh[inside] = True
    x = np.abs(pos[..., 0]); y = pos[..., 1]; z = pos[..., 2]; front = hit & (y < -0.055)
    col = np.empty((size, size, 3), np.float32); col[:] = C.srgb(PAL["skin"])[:3]
    def mix(c, hexc, a):
        t = np.array(C.srgb(hexc)[:3], np.float32); return c*(1 - a[..., None]) + t*a[..., None]
    bx_, bz_, brx, brz = FACE["blush"]; d = np.hypot((x - bx_)/brx, (z - bz_)/brz); col = mix(col, "#d4604f", 0.42*(1 - _ss(0.15, 1.0, d))*front)
    lz, lrx, lrz = FACE["lip"]; d = np.hypot(x/lrx, (z - lz)/lrz); col = mix(col, "#a9524f", 0.62*(1 - _ss(0.7, 1.0, d))*(front & (y < -0.085)))
    d, t = _seg_dist(x, z, FACE["brow"]); th = FACE["brow_t"]*(1.0 - 0.55*t**2)*(0.75 + 0.25*np.minimum(1, t*6)); col = mix(col, "#2a1a20", (1 - _ss(th*0.75, th, d))*front)
    d, t = _seg_dist(x, z, FACE["lash"]); th = FACE["lash_t"]*(0.7 + 0.9*t); col = mix(col, "#1d1216", (1 - _ss(th*0.7, th, d))*front)
    # linear -> sRGB for the 8-bit file
    srgbc = np.where(col <= 0.0031308, col*12.92, 1.055*np.power(np.maximum(col, 1e-8), 1/2.4) - 0.055)
    img = bpy.data.images.get("T_CS_FacePaint_1024.png")
    path = bpy.path.abspath("//../Textures/CanopyScout/T_CS_FacePaint_1024.png")
    if img is None: img = bpy.data.images.load(path)
    if tuple(img.size) != (size, size): img.scale(size, size)
    px = np.ones((size, size, 4), np.float32); px[..., :3] = srgbc
    img.pixels.foreach_set(px.ravel()); img.filepath_raw = path; img.file_format = 'PNG'; img.save(); img.reload()
    return int(hit.sum())
