# Canopy Scout V2 surface materials: procedural fabric, leather, felt, rope, skin, hair and metal (matte, no plastic sheen).
# Applied to the live CS2_* materials so they show in Material Preview; the same node trees are what the bake reads later.
import bpy
import cs2_core as C, cs2_parts as P

def _clean(mat, keep_image=False):
    nt = mat.node_tree
    for n in list(nt.nodes):
        if n.type in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL"): continue
        if keep_image and n.type in ("TEX_IMAGE", "UVMAP"): continue
        nt.nodes.remove(n)
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    return nt, b

class T:
    """Tiny node-building helper bound to one tree."""
    def __init__(self, nt, uvmap=None, stretch=None):
        self.nt = nt
        if uvmap:
            u = nt.nodes.new("ShaderNodeUVMap"); u.uv_map = uvmap; src = u.outputs[0]
        else:
            tc = nt.nodes.new("ShaderNodeTexCoord"); src = tc.outputs["Object"]
        if stretch:
            mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = stretch; nt.links.new(src, mp.inputs[0]); src = mp.outputs[0]
        self.co = src
    def L(self, a, b): self.nt.links.new(a, b)
    def noise(self, scale, detail=3.0, rough=0.55, dist=0.0):
        n = self.nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = scale; n.inputs["Detail"].default_value = detail
        n.inputs["Roughness"].default_value = rough; n.inputs["Distortion"].default_value = dist; self.L(self.co, n.inputs["Vector"]); return n.outputs["Fac"]
    def wave(self, scale, direction, distortion=1.5):
        n = self.nt.nodes.new("ShaderNodeTexWave"); n.wave_type = 'BANDS'; n.bands_direction = direction; n.wave_profile = 'SIN'
        n.inputs["Scale"].default_value = scale; n.inputs["Distortion"].default_value = distortion; n.inputs["Detail"].default_value = 1.0; n.inputs["Detail Scale"].default_value = 6.0
        self.L(self.co, n.inputs["Vector"]); return n.outputs["Fac"]
    def voronoi(self, scale, feature='DISTANCE_TO_EDGE', rand=1.0):
        n = self.nt.nodes.new("ShaderNodeTexVoronoi"); n.feature = feature; n.inputs["Scale"].default_value = scale; n.inputs["Randomness"].default_value = rand
        self.L(self.co, n.inputs["Vector"]); return n.outputs["Distance"]
    def ramp(self, v, p0, p1, c0=(0, 0, 0, 1), c1=(1, 1, 1, 1)):
        n = self.nt.nodes.new("ShaderNodeValToRGB"); e = n.color_ramp.elements; e[0].position = p0; e[0].color = c0; e[1].position = p1; e[1].color = c1
        self.L(v, n.inputs[0]); return n.outputs[0]
    def math(self, op, a, b=None, clamp=False):
        n = self.nt.nodes.new("ShaderNodeMath"); n.operation = op; n.use_clamp = clamp
        for i, x in enumerate((a, b)):
            if x is None: continue
            if isinstance(x, (int, float)): n.inputs[i].default_value = x
            else: self.L(x, n.inputs[i])
        return n.outputs[0]
    def mix(self, fac, a, b, blend='MIX'):
        n = self.nt.nodes.new("ShaderNodeMix"); n.data_type = 'RGBA'; n.blend_type = blend
        for sock, x in ((n.inputs[0], fac), (n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(x, (int, float)): sock.default_value = x
            elif isinstance(x, tuple): sock.default_value = x
            else: self.L(x, sock)
        return n.outputs[2]
    def maprange(self, v, lo, hi):
        n = self.nt.nodes.new("ShaderNodeMapRange"); n.inputs[3].default_value = lo; n.inputs[4].default_value = hi; self.L(v, n.inputs[0]); return n.outputs[0]
    def bump(self, height, strength, distance=0.001):
        n = self.nt.nodes.new("ShaderNodeBump"); n.inputs["Strength"].default_value = strength; n.inputs["Distance"].default_value = distance
        self.L(height, n.inputs["Height"]); return n.outputs[0]

def _sh(col, k): return tuple(min(1.0, c*k) for c in col[:3]) + (1.0,)
def _set(b, **kw):
    names = dict(spec="Specular IOR Level", sheen="Sheen Weight", sheen_r="Sheen Roughness", sss="Subsurface Weight", metal="Metallic", coat="Coat Weight")
    for k, v in kw.items():
        if names[k] in b.inputs: b.inputs[names[k]].default_value = v

def cloth(key, weave=1100.0, dark=0.74, light=1.10, r=(0.86, 0.97), bump=0.55, sheen=0.04, fade=0.07):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    blot = t.ramp(t.noise(7.0, 4.0, 0.6, 0.4), 0.30, 0.72)                 # large sun-fade / dirt patches
    fine = t.ramp(t.noise(420.0, 2.0, 0.6), 0.25, 0.80)                    # thread-level tone
    col = t.mix(blot, _sh(base, dark), _sh(base, light)); col = t.mix(t.math('MULTIPLY', fine, 0.16), col, _sh(base, 0.62))
    worn = t.ramp(t.noise(22.0, 5.0, 0.7), 0.58, 0.80); col = t.mix(t.math('MULTIPLY', worn, fade*3.0, clamp=True), col, _sh(base, 1.32))
    t.L(col, b.inputs["Base Color"])
    wv = t.math('MAXIMUM', t.wave(weave, 'X'), t.wave(weave, 'Z')); wv = t.math('ADD', t.math('MULTIPLY', wv, 0.6), t.math('MULTIPLY', t.noise(weave*0.9, 1.0, 0.5), 0.4))
    wr = t.noise(26.0, 3.0, 0.55, 0.6)                                      # soft creases
    h = t.math('ADD', t.math('MULTIPLY', wv, 0.35), t.math('MULTIPLY', wr, 1.6))
    t.L(t.bump(h, bump, 0.0016), b.inputs["Normal"])
    t.L(t.maprange(t.noise(40.0, 3.0, 0.6), r[0], r[1]), b.inputs["Roughness"]); _set(b, spec=0.18, sheen=sheen, sheen_r=0.6, metal=0.0)

def leather(key, grain=240.0, dark=0.62, light=1.15, r=(0.58, 0.82), bump=0.5, scuff=0.35):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    blot = t.ramp(t.noise(14.0, 5.0, 0.65, 0.5), 0.28, 0.75); col = t.mix(blot, _sh(base, dark), _sh(base, light))
    crack = t.ramp(t.voronoi(grain), 0.0, 0.10)                             # 0 on the grain lines
    col = t.mix(t.math('SUBTRACT', 1.0, crack), col, _sh(base, 0.45))
    sc = t.ramp(t.noise(55.0, 6.0, 0.75, 0.3), 0.62, 0.78); col = t.mix(t.math('MULTIPLY', sc, scuff), col, _sh(base, 1.55))
    t.L(col, b.inputs["Base Color"])
    h = t.math('ADD', t.math('MULTIPLY', crack, 0.7), t.math('MULTIPLY', t.noise(90.0, 4.0, 0.6), 0.6))
    t.L(t.bump(h, bump, 0.0012), b.inputs["Normal"])
    rr = t.math('ADD', t.maprange(t.noise(30.0, 4.0, 0.6), r[0], r[1]), t.math('MULTIPLY', sc, 0.12), clamp=True)
    t.L(rr, b.inputs["Roughness"]); _set(b, spec=0.32, sheen=0.0, metal=0.0)

def felt(key, dark=0.70, light=1.12):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    blot = t.ramp(t.noise(11.0, 5.0, 0.7, 0.6), 0.25, 0.75); col = t.mix(blot, _sh(base, dark), _sh(base, light))
    dust = t.ramp(t.noise(38.0, 6.0, 0.75), 0.60, 0.82); col = t.mix(t.math('MULTIPLY', dust, 0.22), col, _sh(base, 1.35))
    fuzz = t.noise(900.0, 2.0, 0.7); col = t.mix(t.math('MULTIPLY', t.ramp(fuzz, 0.3, 0.8), 0.22), col, _sh(base, 0.6))
    t.L(col, b.inputs["Base Color"])
    h = t.math('ADD', t.math('MULTIPLY', fuzz, 0.5), t.math('MULTIPLY', t.noise(34.0, 3.0, 0.6), 1.2))
    t.L(t.bump(h, 0.45, 0.0012), b.inputs["Normal"]); b.inputs["Roughness"].default_value = 0.95; _set(b, spec=0.12, sheen=0.05, sheen_r=0.7, metal=0.0)

def rope(key):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    tw = t.wave(420.0, 'DIAGONAL', 0.6); col = t.mix(tw, _sh(base, 0.62), _sh(base, 1.12)); col = t.mix(t.ramp(t.noise(60.0, 4.0, 0.7), 0.4, 0.8), col, _sh(base, 0.8))
    t.L(col, b.inputs["Base Color"]); t.L(t.bump(t.math('ADD', tw, t.math('MULTIPLY', t.noise(700.0, 1.0, 0.5), 0.3)), 0.8, 0.0015), b.inputs["Normal"])
    b.inputs["Roughness"].default_value = 0.94; _set(b, spec=0.15, sheen=0.0, metal=0.0)

def metal(key, r=(0.38, 0.62)):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    tar = t.ramp(t.noise(70.0, 5.0, 0.7, 0.4), 0.35, 0.75); t.L(t.mix(tar, _sh(base, 0.55), _sh(base, 1.05)), b.inputs["Base Color"])
    t.L(t.maprange(tar, r[1], r[0]), b.inputs["Roughness"]); t.L(t.bump(t.noise(300.0, 3.0, 0.6), 0.15, 0.0006), b.inputs["Normal"]); _set(b, metal=0.9, spec=0.5)

def rubber(key):
    m = P.M(key); nt, b = _clean(m); t = T(nt); base = C.srgb(P.PAL[key])
    t.L(t.mix(t.ramp(t.noise(45.0, 5.0, 0.7), 0.35, 0.75), _sh(base, 0.7), _sh(base, 1.35)), b.inputs["Base Color"])
    t.L(t.bump(t.noise(260.0, 3.0, 0.6), 0.35, 0.001), b.inputs["Normal"]); b.inputs["Roughness"].default_value = 0.93; _set(b, spec=0.2, metal=0.0)

def skin(matname, key="skin", image=False):
    m = bpy.data.materials.get(matname)
    if m is None: return
    nt, b = _clean(m, keep_image=image); t = T(nt); base = C.srgb(P.PAL[key])
    mot = t.ramp(t.noise(18.0, 3.0, 0.5), 0.25, 0.80)                        # blotchy warm/cool variation
    if image:
        img = next(n for n in nt.nodes if n.type == "TEX_IMAGE"); src = img.outputs[0]
        col = t.mix(t.math('MULTIPLY', t.math('SUBTRACT', 1.0, mot), 0.05), src, (0.50, 0.16, 0.11, 1.0), blend='MULTIPLY')
        col = t.mix(t.math('MULTIPLY', mot, 0.05), col, (1.0, 0.86, 0.74, 1.0), blend='SCREEN')
    else:
        col = t.mix(mot, _sh((base[0]*0.99, base[1]*0.95, base[2]*0.93), 0.97), _sh(base, 1.02))
    t.L(col, b.inputs["Base Color"])
    pore = t.voronoi(1900.0, 'F1'); h = t.math('ADD', t.math('MULTIPLY', pore, 0.5), t.math('MULTIPLY', t.noise(240.0, 2.0, 0.5), 0.5))
    t.L(t.bump(h, 0.18, 0.0005), b.inputs["Normal"]); t.L(t.maprange(t.noise(60.0, 3.0, 0.6), 0.50, 0.68), b.inputs["Roughness"])
    _set(b, spec=0.30, sss=0.12, metal=0.0)
    if "Subsurface Radius" in b.inputs: b.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    if "Subsurface Scale" in b.inputs: b.inputs["Subsurface Scale"].default_value = 0.006

def hair(key, strip=True):
    m = P.M(key); nt, b = _clean(m); base = C.srgb(P.PAL[key])
    t = T(nt, uvmap="HairStrip", stretch=(1400.0, 5.0, 1.0)) if strip else T(nt, stretch=(260.0, 260.0, 12.0))
    st = t.noise(1.0, 2.0, 0.6); st2 = t.noise(3.1, 1.0, 0.5)
    col = t.mix(t.ramp(st, 0.30, 0.72), _sh(base, 0.50), _sh(base, 1.35)); col = t.mix(t.math('MULTIPLY', t.ramp(st2, 0.60, 0.80), 0.5), col, _sh(C.srgb(P.PAL["hairL"]), 1.25))
    t.L(col, b.inputs["Base Color"]); t.L(t.bump(t.math('ADD', st, t.math('MULTIPLY', st2, 0.5)), 0.7, 0.0012), b.inputs["Normal"])
    t.L(t.maprange(st, 0.42, 0.62), b.inputs["Roughness"]); _set(b, spec=0.25, sheen=0.0, metal=0.0)

import os
TILES = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../Textures/CanopyScoutV2/tiles"))

def _img(folder, name, cs):
    path = os.path.join(TILES, folder, name + ".png"); im = bpy.data.images.load(path, check_existing=True); im.colorspace_settings.name = cs
    try: im.filepath = bpy.path.relpath(path)
    except ValueError: pass
    return im

def tiled(key, folder, size=0.12, tint=1.0, bump=0.30, metal=0.0, spec=0.2, uvmap=None, uvscale=(1.0, 1.0), vary=0.12, sat=1.0):
    """Material from a supplied seamless tile set (base colour + roughness; relief from the tile luminance). Box-projected in object space, or on a UV map."""
    m = P.M(key); nt, b = _clean(m); L = nt.links.new
    mp = nt.nodes.new("ShaderNodeMapping")
    if uvmap:
        u = nt.nodes.new("ShaderNodeUVMap"); u.uv_map = uvmap; L(u.outputs[0], mp.inputs[0]); mp.inputs["Scale"].default_value = (uvscale[0], uvscale[1], 1.0)
    else:
        tc = nt.nodes.new("ShaderNodeTexCoord"); L(tc.outputs["Object"], mp.inputs[0]); mp.inputs["Scale"].default_value = (1.0/size,)*3
    def tex(name, cs):
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = _img(folder, name, cs); t.interpolation = 'Cubic'
        if not uvmap: t.projection = 'BOX'; t.projection_blend = 0.25
        L(mp.outputs[0], t.inputs[0]); return t
    bc = tex("basecolor", "sRGB"); ro = tex("roughness", "Non-Color")
    t = T(nt); big = t.ramp(t.noise(6.0, 3.0, 0.6, 0.4), 0.30, 0.72)                 # breaks up the repeat of the 256 px tile
    lo = (tint*(1 - vary),)*3 + (1.0,); hi = (tint*(1 + vary*0.5),)*3 + (1.0,)
    hs = nt.nodes.new("ShaderNodeHueSaturation"); hs.inputs["Saturation"].default_value = sat; L(bc.outputs[0], hs.inputs["Color"])
    col = t.mix(1.0, hs.outputs[0], t.mix(big, lo, hi), blend='MULTIPLY'); L(col, b.inputs["Base Color"])
    rr = t.math('MAXIMUM', ro.outputs[0], 0.45 if metal < 0.5 else 0.30); L(rr, b.inputs["Roughness"])
    bw = nt.nodes.new("ShaderNodeRGBToBW"); L(bc.outputs[0], bw.inputs[0]); L(t.bump(bw.outputs[0], bump, 0.0012), b.inputs["Normal"])
    _set(b, spec=spec, sheen=0.0, metal=metal)

def apply_tiles():
    for k, f, kw in (("jacket", "jacket-olive-twill", dict(size=0.24, bump=0.10, sat=0.85)), ("jacketD", "jacket-olive-twill", dict(size=0.24, bump=0.10, tint=0.78, sat=0.85)), ("trouser", "trousers-tan-canvas", dict(size=0.24, bump=0.08, sat=0.78, tint=0.95)),
                     ("cuff", "trousers-tan-canvas", dict(size=0.24, bump=0.08, sat=0.78, tint=0.80)), ("panel", "trousers-olive-reinforcement", dict(size=0.14, bump=0.15)), ("top", "undershirt-ivory-rib-knit", dict(size=0.09, vary=0.05)),
                     ("glove", "glove-slate-fabric", dict(size=0.08)), ("gloveD", "glove-slate-fabric", dict(size=0.08, tint=0.8)),
                     ("belt", "belt-and-pouch-leather", dict(size=0.10, spec=0.3)), ("pouch", "belt-and-pouch-leather", dict(size=0.14, spec=0.3)),
                     ("pouchD", "belt-and-pouch-leather", dict(size=0.14, tint=0.80, spec=0.3)), ("strap", "belt-and-pouch-leather", dict(size=0.10, tint=0.72, spec=0.3)),
                     ("boot", "boot-brown-leather", dict(size=0.16, spec=0.3)), ("bootD", "boot-brown-leather", dict(size=0.16, tint=0.80, spec=0.3)),
                     ("sole", "boot-outsole-rubber", dict(size=0.08)), ("lace", "bootlace-brown-braid", dict(size=0.012, vary=0.0)),
                     ("hat", "hat-felt", dict(size=0.22, bump=0.12)), ("hatband", "hatband-leather", dict(size=0.10, spec=0.3)),
                     ("rope", "rope-sage-braid", dict(size=0.030, vary=0.05, bump=0.6)), ("ropeD", "rope-sage-braid", dict(size=0.030, tint=0.82, vary=0.05, bump=0.6)),
                     ("brass", "hardware-aged-bronze", dict(size=0.06, metal=0.9, spec=0.5, bump=0.15)), ("skin", "skin-warm-freckled", dict(size=0.11, vary=0.04, bump=0.12, spec=0.3)),
                     ("hair", "hair-chestnut-strands", dict(uvmap="HairStrip", uvscale=(14.0, 7.0), vary=0.2, bump=0.6, spec=0.25)),
                     ("hairL", "hair-chestnut-strands", dict(uvmap="HairStrip", uvscale=(14.0, 7.0), tint=1.2, vary=0.2, bump=0.6, spec=0.25)),
                     ("hairD", "hair-chestnut-strands", dict(uvmap="HairStrip", uvscale=(14.0, 7.0), tint=0.7, vary=0.2, bump=0.6, spec=0.25))):
        if os.path.isdir(os.path.join(TILES, f)): tiled(k, f, **kw)

def occlude(mat, strength=0.55, distance=0.06, tint=(0.30, 0.22, 0.17, 1.0)):
    """Painted-in contact shading: darken creases and overlaps in the base colour (also read by the bake)."""
    nt = mat.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); sock = b.inputs["Base Color"]
    ao = nt.nodes.new("ShaderNodeVertexColor"); ao.layer_name = "CS2_AO"          # baked by cs2_detail.bake_ao (engine independent)
    rp = nt.nodes.new("ShaderNodeValToRGB"); rp.color_ramp.elements[0].position = 0.25; rp.color_ramp.elements[1].position = 0.92; nt.links.new(ao.outputs["Color"], rp.inputs[0])
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0; nt.links.new(rp.outputs[0], inv.inputs[1])
    fac = nt.nodes.new("ShaderNodeMath"); fac.operation = 'MULTIPLY'; fac.inputs[1].default_value = strength; nt.links.new(inv.outputs[0], fac.inputs[0])
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'; mx.inputs[7].default_value = tint; nt.links.new(fac.outputs[0], mx.inputs[0])
    if sock.is_linked: nt.links.new(sock.links[0].from_socket, mx.inputs[6])
    else: mx.inputs[6].default_value = tuple(sock.default_value)
    nt.links.new(mx.outputs[2], sock)

def add_folds(mat, zr, zstops, sleeve=False, scale=10.0, strength=1.0, dark=0.38, dist=0.007):
    """Compression folds (ankle, knee, crotch, hem, sleeve) as bump plus painted valley shading. zstops: (z, weight) pairs inside zr."""
    nt = mat.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); L = nt.links.new
    tc = nt.nodes.new("ShaderNodeTexCoord"); sp = nt.nodes.new("ShaderNodeSeparateXYZ"); L(tc.outputs["Object"], sp.inputs[0])
    wn = nt.nodes.new("ShaderNodeTexNoise"); wn.inputs["Scale"].default_value = 6.5; wn.inputs["Detail"].default_value = 1.5; L(tc.outputs["Object"], wn.inputs["Vector"])
    vs = nt.nodes.new("ShaderNodeVectorMath"); vs.operation = 'SUBTRACT'; vs.inputs[1].default_value = (0.5, 0.5, 0.5); L(wn.outputs["Color"], vs.inputs[0])
    vk = nt.nodes.new("ShaderNodeVectorMath"); vk.operation = 'SCALE'; vk.inputs["Scale"].default_value = 0.16; L(vs.outputs[0], vk.inputs[0])
    va = nt.nodes.new("ShaderNodeVectorMath"); va.operation = 'ADD'; L(tc.outputs["Object"], va.inputs[0]); L(vk.outputs[0], va.inputs[1]); warped = va.outputs[0]
    pn = nt.nodes.new("ShaderNodeTexNoise"); pn.inputs["Scale"].default_value = 11.0; pn.inputs["Detail"].default_value = 1.0; L(tc.outputs["Object"], pn.inputs["Vector"])
    pr = nt.nodes.new("ShaderNodeValToRGB"); pr.color_ramp.elements[0].position = 0.38; pr.color_ramp.elements[1].position = 0.62; L(pn.outputs["Fac"], pr.inputs[0]); patch = pr.outputs[0]
    def wave(direction, sc):
        w = nt.nodes.new("ShaderNodeTexWave"); w.wave_type = 'BANDS'; w.bands_direction = direction; w.wave_profile = 'SIN'
        w.inputs["Scale"].default_value = sc; w.inputs["Distortion"].default_value = 3.2; w.inputs["Detail"].default_value = 2.0; w.inputs["Detail Scale"].default_value = 0.35
        L(warped, w.inputs["Vector"]); return w.outputs["Fac"]
    def mul(a, c):
        m = nt.nodes.new("ShaderNodeMath"); m.operation = 'MULTIPLY'
        for i, x in enumerate((a, c)):
            if isinstance(x, (int, float)): m.inputs[i].default_value = x
            else: L(x, m.inputs[i])
        return m.outputs[0]
    mr = nt.nodes.new("ShaderNodeMapRange"); mr.inputs[1].default_value = zr[0]; mr.inputs[2].default_value = zr[1]; L(sp.outputs["Z"], mr.inputs[0])
    rp = nt.nodes.new("ShaderNodeValToRGB"); el = rp.color_ramp.elements
    for i, (z, w) in enumerate(zstops):
        pos = (z - zr[0])/(zr[1] - zr[0]); e = el[i] if i < 2 else el.new(pos); e.position = pos; e.color = (w, w, w, 1)
    L(mr.outputs[0], rp.inputs[0]); mask = mul(rp.outputs[0], patch); wz = wave('Z', scale); H = mul(wz, mask)
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0; L(wz, inv.inputs[1])
    pw = nt.nodes.new("ShaderNodeMath"); pw.operation = 'POWER'; pw.inputs[1].default_value = 2.5; L(inv.outputs[0], pw.inputs[0]); valley = mul(pw.outputs[0], mask)
    if sleeve:
        ab = nt.nodes.new("ShaderNodeMath"); ab.operation = 'ABSOLUTE'; L(sp.outputs["X"], ab.inputs[0])
        sm = nt.nodes.new("ShaderNodeMapRange"); sm.interpolation_type = 'SMOOTHSTEP'; sm.inputs[1].default_value = 0.165; sm.inputs[2].default_value = 0.215; L(ab.outputs[0], sm.inputs[0])
        wx = wave('X', scale*1.15); ivx = nt.nodes.new("ShaderNodeMath"); ivx.operation = 'SUBTRACT'; ivx.inputs[0].default_value = 1.0; L(wx, ivx.inputs[1])
        def lerp(a, c):
            m = nt.nodes.new("ShaderNodeMix"); m.data_type = 'FLOAT'; L(sm.outputs[0], m.inputs[0]); L(a, m.inputs[2]); L(c, m.inputs[3]); return m.outputs[0]
        H = lerp(H, mul(mul(wx, patch), 0.8)); valley = lerp(valley, mul(mul(mul(ivx.outputs[0], ivx.outputs[0]), patch), 0.7))
    bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Strength"].default_value = strength; bp.inputs["Distance"].default_value = dist; L(H, bp.inputs["Height"])
    ns = b.inputs["Normal"]
    if ns.is_linked: L(ns.links[0].from_socket, bp.inputs["Normal"])
    L(bp.outputs[0], ns)
    cs = b.inputs["Base Color"]; mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'; mx.inputs[7].default_value = (0.42, 0.34, 0.27, 1.0)
    L(mul(valley, dark), mx.inputs[0])
    if cs.is_linked: L(cs.links[0].from_socket, mx.inputs[6])
    else: mx.inputs[6].default_value = tuple(cs.default_value)
    L(mx.outputs[2], cs)

TROUSER_FOLDS = ((0.30, 1.03), ((0.30, 1.0), (0.40, 0.9), (0.47, 0.10), (0.52, 0.55), (0.60, 0.05), (0.80, 0.0), (0.87, 0.55), (0.94, 0.10), (1.03, 0.0)))
JACKET_FOLDS = ((1.15, 1.48), ((1.15, 0.60), (1.21, 0.15), (1.30, 0.0), (1.40, 0.0), (1.48, 0.0)))

def apply_all():
    for k, kw in (("jacket", {}), ("jacketD", dict(dark=0.70)), ("trouser", dict(weave=1000.0, fade=0.14, bump=0.35)), ("panel", dict(weave=900.0, bump=0.7)),
                  ("cuff", dict(weave=700.0, bump=0.8)), ("top", dict(weave=1500.0, dark=0.86, light=1.04, bump=0.35, fade=0.02, sheen=0.03)),
                  ("glove", dict(weave=1300.0, dark=0.72)), ("gloveD", dict(weave=1300.0, dark=0.72))): cloth(k, **kw)
    for k, kw in (("belt", {}), ("pouch", dict(scuff=0.45)), ("pouchD", dict(scuff=0.45)), ("strap", {}), ("boot", dict(grain=200.0, scuff=0.5, r=(0.62, 0.86))),
                  ("bootD", dict(grain=200.0, scuff=0.45, r=(0.62, 0.86))), ("hatband", dict(grain=300.0, r=(0.6, 0.8))), ("button", dict(grain=400.0))): leather(k, **kw)
    felt("hat"); rope("rope"); rope("ropeD"); rope("lace"); metal("brass"); metal("steel", r=(0.30, 0.50)); rubber("sole")
    skin("CS2_skin"); skin("CS2_nail"); skin("CS2_SkinHead", image=True)
    hair("hair"); hair("hairL"); hair("hairD")
    apply_tiles()
    b = next(n for n in P.M("skin").node_tree.nodes if n.type == "BSDF_PRINCIPLED"); _set(b, sss=0.10)
    for m in bpy.data.materials:
        if m.name.startswith("CS2_") and m.name not in ("CS2_Eye", "CS2_brass", "CS2_steel"):
            occlude(m, strength=0.55 if "kin" in m.name else 0.85)
    for k in ("trouser", "panel"): add_folds(P.M(k), *TROUSER_FOLDS, scale=13.0)
    for k in ("jacket", "jacketD"): add_folds(P.M(k), *JACKET_FOLDS, sleeve=True, scale=14.0, strength=0.9)
    add_folds(P.M("cuff"), (0.28, 0.34), ((0.28, 0.8), (0.34, 0.8)), scale=16.0, strength=0.7, dark=0.3)
    e = bpy.data.materials.get("CS2_Eye")
    if e:
        b = next(n for n in e.node_tree.nodes if n.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = 0.22; _set(b, spec=0.45)
    return sorted(m.name for m in bpy.data.materials if m.name.startswith("CS2_"))
