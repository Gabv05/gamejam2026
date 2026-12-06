# JAM-084 rune props: bake helper maps in Cycles, composite the texture set in numpy, hook up materials.
#   Blender -b SourceArt/Blender/Runes.blend --factory-startup --python-exit-code 1 -P rn_textures.py
# Helper bakes (EMIT, encoded): object position, true normal, (bevel edge mask, glow-slot flag), AO, and a
# tangent-space NORMAL bake through a Bevel node (rounded chamfers). Everything else (stone colour, moss,
# joints, chips, carved glyphs, emission) is computed per texel from those maps, so the textures follow the
# geometry exactly. Detail height becomes tangent normals via UV-space gradients (islands are unmirrored and
# at one texel density), whiteout-blended over the bevel normal. OpenGL (+Y) normals for Unity.
# Palette (sRGB) measured by rn_palette.py: temple limestone 0.67/0.58/0.455 (p10 0.52/0.47/0.38, p90
# 0.78/0.69/0.55), temple+golem moss 0.416/0.504/0.229, golem stone 0.42/0.44/0.39 (p10 0.31/0.345/0.31,
# p90 0.52/0.53/0.46), golem eyes 0.73/0.70/0.33, foundation 0.365/0.313/0.258.
import bpy, numpy as np, os, json, math, shutil, sys

ROOT = "/Users/lewis/Documents/GameJam2026"
MASTER = ROOT + "/SourceArt/Textures/Runes"; RUNTIME = ROOT + "/Assets/_Game/Art/Textures/Runes"
REVIEW = ROOT + "/SourceArt/References/Runes"
INFO = json.load(open(REVIEW + "/rn_build.json"))
TD = INFO["target_px_per_m"]
os.makedirs(MASTER, exist_ok=True); os.makedirs(RUNTIME, exist_ok=True)
POS_S = 8.0     # position encoding: p / POS_S + 0.5
sc = bpy.context.scene

# ------------------------------------------------------------------ cycles setup
sc.render.engine = "CYCLES"
try:
    pr = bpy.context.preferences.addons["cycles"].preferences
    pr.compute_device_type = "METAL"; pr.get_devices()
    for d in pr.devices: d.use = True
    sc.cycles.device = "GPU"
except Exception as e:
    print("GPU setup failed", e)
sc.world = sc.world or bpy.data.worlds.new("World")

def new_img(name, res):
    im = bpy.data.images.get(name)
    if im: bpy.data.images.remove(im)
    im = bpy.data.images.new(name, res, res, alpha=True, float_buffer=True)
    im.generated_color = (0, 0, 0, 0); im.colorspace_settings.name = "Non-Color"
    return im

def pass_mat(kind, flag, img, bevel_r):
    m = bpy.data.materials.new(f"BK_{kind}_{flag}"); m.use_nodes = True
    nt = m.node_tree; N, L = nt.nodes, nt.links
    for n in list(N): N.remove(n)
    out = N.new("ShaderNodeOutputMaterial")
    tex = N.new("ShaderNodeTexImage"); tex.image = img; N.active = tex
    geo = N.new("ShaderNodeNewGeometry")
    if kind in ("pos", "nrm", "misc"):
        em = N.new("ShaderNodeEmission"); em.inputs["Strength"].default_value = 1.0
        L.new(em.outputs[0], out.inputs["Surface"])
        if kind == "pos":
            vm = N.new("ShaderNodeVectorMath"); vm.operation = "MULTIPLY_ADD"
            vm.inputs[1].default_value = (1 / POS_S,) * 3; vm.inputs[2].default_value = (0.5,) * 3
            L.new(geo.outputs["Position"], vm.inputs[0]); L.new(vm.outputs[0], em.inputs["Color"])
        elif kind == "nrm":
            vm = N.new("ShaderNodeVectorMath"); vm.operation = "MULTIPLY_ADD"
            vm.inputs[1].default_value = (0.5,) * 3; vm.inputs[2].default_value = (0.5,) * 3
            L.new(geo.outputs["True Normal"], vm.inputs[0]); L.new(vm.outputs[0], em.inputs["Color"])
        else:
            bev = N.new("ShaderNodeBevel"); bev.samples = 16; bev.inputs["Radius"].default_value = bevel_r
            dot = N.new("ShaderNodeVectorMath"); dot.operation = "DOT_PRODUCT"
            L.new(bev.outputs[0], dot.inputs[0]); L.new(geo.outputs["True Normal"], dot.inputs[1])
            inv = N.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
            L.new(dot.outputs["Value"], inv.inputs[1])
            cc = N.new("ShaderNodeCombineColor"); L.new(inv.outputs[0], cc.inputs[0]); cc.inputs[1].default_value = float(flag)
            L.new(cc.outputs[0], em.inputs["Color"])
    elif kind == "tnrm":
        b = N.new("ShaderNodeBsdfPrincipled"); bev = N.new("ShaderNodeBevel"); bev.samples = 16
        bev.inputs["Radius"].default_value = bevel_r
        L.new(bev.outputs[0], b.inputs["Normal"]); L.new(b.outputs[0], out.inputs["Surface"])
    elif kind == "ao":
        b = N.new("ShaderNodeBsdfDiffuse"); L.new(b.outputs[0], out.inputs["Surface"])
    return m

def bake(objs, kind, res, bevel_r=0.02, ao_dist=0.3):
    img = new_img(f"BK_{objs[0].name}_{kind}", res)
    saved = {o.name: [s.material for s in o.material_slots] for o in objs}
    mats = [pass_mat(kind, 0, img, bevel_r), pass_mat(kind, 1, img, bevel_r)]
    for o in objs:
        for i, s in enumerate(o.material_slots): s.material = mats[min(i, 1)]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True); o.hide_render = False
    for o in sc.objects:
        if o not in objs: o.hide_render = True
    bpy.context.view_layer.objects.active = objs[0]
    margin = max(8, res // 64)
    sc.cycles.samples = {"pos": 1, "nrm": 1, "misc": 16, "tnrm": 16, "ao": 64}[kind]
    if kind == "ao": sc.world.light_settings.distance = ao_dist
    btype = {"pos": "EMIT", "nrm": "EMIT", "misc": "EMIT", "tnrm": "NORMAL", "ao": "AO"}[kind]
    kw = dict(type=btype, margin=margin, margin_type="EXTEND", use_clear=True, use_selected_to_active=False, target="IMAGE_TEXTURES")
    if btype == "NORMAL": kw.update(normal_space="TANGENT", normal_r="POS_X", normal_g="POS_Y", normal_b="POS_Z")
    r = bpy.ops.object.bake(**kw)
    assert "FINISHED" in r, (kind, r)
    for o in objs:
        for s, m in zip(o.material_slots, saved[o.name]): s.material = m
    for m in mats: bpy.data.materials.remove(m)
    a = np.empty(res * res * 4, np.float32); img.pixels.foreach_get(a)
    bpy.data.images.remove(img)
    return a.reshape(res, res, 4)          # row 0 = v 0

# ------------------------------------------------------------------ noise and shapes
def _hash(ix, iy, iz):
    n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791)
    n = (n ^ (n >> 13)) * 1274126177
    n = n ^ (n >> 16)
    return (n & 0xFFFFFF).astype(np.float32) / float(0xFFFFFF)

def vnoise(p):
    i = np.floor(p).astype(np.int64); f = (p - i).astype(np.float32); u = f * f * (3 - 2 * f)
    x, y, z = i[:, 0], i[:, 1], i[:, 2]
    def c(dx, dy, dz): return _hash(x + dx, y + dy, z + dz)
    x0 = c(0, 0, 0) * (1 - u[:, 0]) + c(1, 0, 0) * u[:, 0]; x1 = c(0, 1, 0) * (1 - u[:, 0]) + c(1, 1, 0) * u[:, 0]
    x2 = c(0, 0, 1) * (1 - u[:, 0]) + c(1, 0, 1) * u[:, 0]; x3 = c(0, 1, 1) * (1 - u[:, 0]) + c(1, 1, 1) * u[:, 0]
    y0 = x0 * (1 - u[:, 1]) + x1 * u[:, 1]; y1 = x2 * (1 - u[:, 1]) + x3 * u[:, 1]
    return y0 * (1 - u[:, 2]) + y1 * u[:, 2]

def fbm(p, octaves=4, seed=0.0):
    s, a, t = 0.0, 0.5, 0.0
    for k in range(octaves):
        s = s + a * vnoise(p * (2 ** k) + seed * 17.13 + k * 3.7); t += a; a *= 0.5
    return s / t

def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def mix(a, b, t):
    t = np.asarray(t)[..., None] if np.ndim(t) == 1 else t
    return a * (1 - t) + b * t

# glyphs in a unit box x -1..1, y -1.3..1.3 (stepped Mesoamerican-style marks, the golem "eye" diamond)
GLYPHS = {
    "cross":    [[(-1, 0), (1, 0)], [(0, -1.3), (0, 1.3)], [(-0.5, -0.55), (0.5, -0.55), (0.5, 0.55), (-0.5, 0.55), (-0.5, -0.55)]],
    "eye":      [[(0, 1.3), (1, 0), (0, -1.3), (-1, 0), (0, 1.3)], [(0, 0.28), (0, -0.28)]],
    "fret":     [[(-1, -1.3), (1, -1.3), (1, 0.65), (-0.45, 0.65), (-0.45, -0.4), (0.35, -0.4)], [(-1, -1.3), (-1, 1.3)]],
    "sun":      [[(-1, 0), (1, 0)], [(0, -1.3), (0, 1.3)], [(-0.7, -0.9), (0.7, 0.9)], [(-0.7, 0.9), (0.7, -0.9)]],
    "mountain": [[(-1, -1.3), (-0.3, 0.5), (0.1, -0.2), (1, 1.3)], [(-1, -1.3), (1, -1.3)], [(-0.2, 1.3), (0.4, 1.3)]],
    "hook":     [[(-1, 1.3), (-1, -1.3), (1, -1.3), (1, 0.1), (0, 0.1)], [(0.4, 1.3), (1, 1.3)]],
    "trident":  [[(0, -1.3), (0, 1.3)], [(-1, 1.3), (-1, 0.3), (1, 0.3), (1, 1.3)], [(-0.6, -1.3), (0.6, -1.3)]],
    "steps":    [[(-1, -1.3), (-1, -0.4), (-0.35, -0.4), (-0.35, 0.45), (0.35, 0.45), (0.35, 1.3), (1, 1.3)], [(-1, -1.3), (1, -1.3)]],
}
ORDER = ["eye", "steps", "fret", "mountain", "cross", "hook", "trident", "sun"]

def seg_dist(q, segs):
    d = np.full(len(q), 1e9, np.float32)
    for poly in segs:
        for a, b in zip(poly[:-1], poly[1:]):
            a = np.array(a, np.float32); b = np.array(b, np.float32); ab = b - a
            t = np.clip(((q - a) @ ab) / max(ab @ ab, 1e-9), 0, 1)
            d = np.minimum(d, np.linalg.norm(q - (a + t[:, None] * ab), axis=1))
    return d

def glyph_mask(x, y, name, scale, width):
    """x, y in metres relative to the glyph centre; glyph is 2*scale wide; stroke `width` metres."""
    d = seg_dist(np.stack([x / scale, y / scale], 1).astype(np.float32), GLYPHS[name]) * scale
    return 1 - sstep(width * 0.55, width, d)

def groove(dist, w):
    return 1 - sstep(0, w, np.abs(dist))

# ------------------------------------------------------------------ helpers on maps
def decode(maps, mask):
    P = (maps["pos"][..., :3][mask] - 0.5) * POS_S
    Nn = maps["nrm"][..., :3][mask] * 2 - 1
    Nn /= np.maximum(np.linalg.norm(Nn, axis=1, keepdims=True), 1e-6)
    edge = np.clip(maps["misc"][..., 0][mask] * 6.0, 0, 1)
    glow = maps["misc"][..., 1][mask] > 0.5
    ao = np.clip(maps["ao"][..., 0][mask], 0, 1)
    return P, Nn, edge, glow, ao

def height_to_normal(H, mask):
    """UV-space height (m) -> tangent normal. One texel = 1/TD m."""
    Hp = H.copy()
    for _ in range(4):                                     # pull values a few texels past the coverage
        m = ~mask
        nb = np.stack([np.roll(Hp, s, a) for a in (0, 1) for s in (1, -1)])
        Hp[m] = nb.mean(0)[m]
    gx = (np.roll(Hp, -1, 1) - np.roll(Hp, 1, 1)) * 0.5 * TD
    gy = (np.roll(Hp, -1, 0) - np.roll(Hp, 1, 0)) * 0.5 * TD
    n = np.stack([-gx, -gy, np.ones_like(gx)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)

def whiteout(n1, n2):
    n = np.stack([n1[..., 0] + n2[..., 0], n1[..., 1] + n2[..., 1], n1[..., 2] * n2[..., 2]], -1)
    return n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)

def save_png(arr, path, colorspace, alpha=None):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=alpha is not None, float_buffer=False)
    img.colorspace_settings.name = colorspace
    a = alpha if alpha is not None else np.ones((h, w), np.float32)
    rgba = np.concatenate([arr[..., :3], a[..., None]], -1)
    img.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path; img.file_format = "PNG"
    img.save(); bpy.data.images.remove(img)

GLOW = np.array([1.0, 0.68, 0.24], np.float32)        # golem-eye gold pushed warm (placeholder M_GolemRuneGlow amber)
GLOW_CORE = np.array([1.0, 0.85, 0.52], np.float32)

# ------------------------------------------------------------------ per-asset look
def look_shrine(P, Nn, edge, glow, ao):
    n = len(P); z = P[:, 2]
    base = np.zeros((n, 3), np.float32); H = np.zeros(n, np.float32); S = np.zeros(n, np.float32); E = np.zeros((n, 3), np.float32)
    f1 = fbm(P * 3.0, 4, 1.0); f2 = fbm(P * 9.0, 3, 2.0); f3 = vnoise(P * 4.5 + 11.0)
    # limestone (temple palette)
    lime = mix(np.array([0.60, 0.515, 0.40]), np.array([0.75, 0.66, 0.52]), f1 * 0.7 + f2 * 0.3)
    chips = sstep(0.60, 0.64, f3)
    lime = mix(lime, np.array([0.79, 0.71, 0.57]), np.clip(edge * 0.8 + chips * 0.35, 0, 1))
    H += 0.0018 * f2 - 0.0028 * chips
    # block joints: courses on vertical faces, a tile grid on the plinth top
    vert = np.abs(Nn[:, 2]) < 0.5; up = Nn[:, 2] > 0.5
    tang = np.where(np.abs(Nn[:, 0]) > np.abs(Nn[:, 1]), P[:, 1], P[:, 0])
    j = np.zeros(n, np.float32)
    course = vert & (z > 0.3) & (z < 1.1)
    j = np.maximum(j, np.where(course, groove(((z - 0.27) / 0.283 + 0.5) % 1.0 - 0.5, 0.02 / 0.283), 0))
    j = np.maximum(j, np.where(vert & (z < 0.32), groove((tang / 0.42 + 0.5) % 1.0 - 0.5, 0.018 / 0.42), 0))
    j = np.maximum(j, np.where(up & (z < 0.2), np.maximum(groove((P[:, 0] / 0.4 + 0.5) % 1 - 0.5, 0.03), groove((P[:, 1] / 0.4 + 0.5) % 1 - 0.5, 0.03)), 0))
    lime = mix(lime, np.array([0.42, 0.36, 0.27]), j * 0.8)
    H -= 0.006 * j
    # moss: up faces, joints, ground band and cavities, broken by noise
    mm = (sstep(0.5, 0.9, Nn[:, 2]) * 0.55 + j * 0.5 + (1 - ao) * 0.9 + sstep(0.35, 0.0, z) * 0.45) * (0.45 + 0.9 * fbm(P * 2.2, 3, 5.0))
    moss = sstep(0.55, 0.75, mm) * (~glow)
    mcol = mix(np.array([0.26, 0.31, 0.12]), np.array([0.43, 0.52, 0.23]), fbm(P * 7.0, 2, 6.0))
    base[:] = mix(lime, mcol, moss); H += 0.0015 * moss
    S[:] = 0.2 + 0.08 * f2 - 0.08 * j - 0.08 * moss
    # glow slot: crystal (z > 1.33) and four carved rune panels
    crys = glow & (z > 1.33); pan = glow & ~crys
    if pan.any():
        nx, ny = Nn[pan, 0], Nn[pan, 1]
        ax = np.where(np.abs(nx) > np.abs(ny), np.where(nx > 0, 0, 1), np.where(ny > 0, 2, 3))   # +X, -X, +Y, -Y
        sx = np.choose(ax, [0.0, 0.0, -1.0, 1.0]); sy = np.choose(ax, [1.0, -1.0, 0.0, 0.0])     # right = (-ny, nx)
        u = P[pan, 0] * sx + P[pan, 1] * sy
        zp = z[pan]; v = np.zeros_like(zp); g = np.zeros_like(zp)
        names = {0: "eye", 1: "sun", 2: "fret", 3: "cross"}
        for k in range(4):
            m = ax == k
            if not m.any(): continue
            zc = 0.5 * (zp[m].min() + zp[m].max()); v[m] = zp[m] - zc
            g[m] = np.maximum(glyph_mask(u[m], v[m], names[k], 0.165, 0.032),
                              np.maximum(glyph_mask(u[m], v[m] - 0.25, "steps", 0.03, 0.012) * (np.abs(u[m]) < 0.2), 0))
        bg = mix(np.array([0.44, 0.37, 0.28]), np.array([0.54, 0.46, 0.35]), f1[pan] * 0.7 + f2[pan] * 0.3)   # recessed limestone, a shade darker
        base[pan] = mix(bg, np.array([0.90, 0.68, 0.32]), g)
        H[pan] = 0.0015 * f2[pan] - 0.005 * g
        S[pan] = 0.3 + 0.35 * g
        E[pan] = (g[:, None] * mix(GLOW, GLOW_CORE, sstep(0.7, 1.0, g)))
    if crys.any():
        facet = fbm(Nn[crys] * 2.5 + 3.0, 2, 7.0)                    # per-facet brightness (flat facets)
        grad = sstep(1.36, 2.12, z[crys])
        lvl = np.clip(0.62 + 0.3 * facet + 0.15 * grad + 0.25 * edge[crys], 0, 1)
        base[crys] = mix(np.array([0.95, 0.66, 0.26]), np.array([1.0, 0.86, 0.55]), lvl)
        E[crys] = mix(GLOW, GLOW_CORE, edge[crys] * 0.8)[:] * lvl[:, None]
        H[crys] = 0.0; S[crys] = 0.82
    return base, H, S, E

def look_circle(P, Nn, edge, glow, ao):
    n = len(P); z = P[:, 2]; r = np.hypot(P[:, 0], P[:, 1]); th = np.arctan2(P[:, 1], P[:, 0])
    base = np.zeros((n, 3), np.float32); H = np.zeros(n, np.float32); S = np.zeros(n, np.float32); E = np.zeros((n, 3), np.float32)
    f1 = fbm(P * 1.6, 4, 1.0); f2 = fbm(P * 8.0, 3, 2.0); f3 = vnoise(P * 3.5 + 11.0)
    stone = (z > 0.19) | (r > 3.27)          # standing stones and their boulder chunks (golem rock)
    dais = ~stone
    # --- dais: temple-cut slabs, a warm grey between temple limestone and golem stone
    d = dais & ~glow
    slab = mix(np.array([0.50, 0.465, 0.39]), np.array([0.64, 0.585, 0.48]), f1 * 0.75 + f2 * 0.25)
    chips = sstep(0.62, 0.66, f3)
    slab = mix(slab, np.array([0.70, 0.64, 0.53]), np.clip(edge * 0.9 + chips * 0.3, 0, 1))
    deg = np.degrees(th)
    def rad_joint(step, off): return groove(((deg - off) / step + 0.5) % 1.0 - 0.5, 0.03 / (np.radians(step) * np.maximum(r, 0.3)))
    j = np.zeros(n, np.float32)
    j = np.maximum(j, groove(r - 1.5, 0.018)); j = np.maximum(j, groove(r - 2.1, 0.018))
    j = np.maximum(j, np.where((r > 0.9) & (r < 1.5), rad_joint(20, 10), 0))
    j = np.maximum(j, np.where((r > 1.5) & (r < 2.1), rad_joint(15, 2.5), 0))
    j = np.maximum(j, np.where((r > 2.1) & (r < 2.55), rad_joint(12, 8.5), 0))
    j = np.maximum(j, np.where((r > 2.85) & (Nn[:, 2] > 0.9), rad_joint(10, 5), 0))
    j = np.maximum(j, np.where((r > 3.1) & (Nn[:, 2] < 0.9), rad_joint(10, 5), 0))
    j *= d
    slab = mix(slab, np.array([0.36, 0.33, 0.27]), j * 0.85)
    near_stone = np.zeros(n, np.float32)
    for b in INFO["stone_boxes"]:
        ox, oy = b["origin"][0], b["origin"][1]
        near_stone = np.maximum(near_stone, sstep(0.75, 0.25, np.hypot(P[:, 0] - ox, P[:, 1] - oy)))
    mm = (sstep(2.95, 3.3, r) * 0.6 + j * 0.65 + near_stone * 0.6 + (1 - ao) * 1.2) * (0.35 + 0.9 * fbm(P * 1.8, 3, 5.0))
    moss_d = sstep(0.5, 0.7, mm) * d
    # --- standing stones: golem rock, heavy moss on tops and upper faces
    golem = mix(np.array([0.33, 0.355, 0.32]), np.array([0.53, 0.54, 0.47]), f1 * 0.6 + fbm(P * 4.0, 3, 3.0) * 0.4)
    golem = mix(golem, np.array([0.58, 0.58, 0.51]), np.clip(edge * 0.9, 0, 1))
    up = sstep(0.25, 0.75, Nn[:, 2])
    mm_s = (up * 0.9 + sstep(0.6, 1.2, z) * 0.25 + (1 - ao) * 0.8 + sstep(0.35, 0.1, z) * 0.3) * (0.4 + 0.9 * fbm(P * 2.6, 3, 8.0))
    moss_s = sstep(0.5, 0.68, mm_s) * stone * (~glow)
    mcol = mix(np.array([0.25, 0.30, 0.11]), np.array([0.42, 0.51, 0.23]), fbm(P * 6.0, 2, 6.0))
    base[:] = np.where(stone[:, None], golem, slab)
    moss = moss_d + moss_s
    base = mix(base, mcol, moss)
    H += np.where(stone, 0.004 * fbm(P * 5.0, 3, 9.0) - 0.004 * sstep(0.58, 0.63, vnoise(P * 3.0 + 4.0)), 0.0018 * f2 - 0.0028 * chips - 0.006 * j)
    H += 0.0015 * moss
    S[:] = np.where(stone, 0.26, 0.2) + 0.08 * f2 - 0.08 * j - 0.1 * moss
    # --- glow floor: centre disc, six spokes, ring channel of 24 runes
    gf = glow & dais
    if gf.any():
        rr, tt = r[gf], th[gf]; g = np.zeros(gf.sum(), np.float32)
        disc = rr < 0.9; spoke = (rr >= 0.9) & (rr <= 2.55); ring = rr > 2.55
        if disc.any():
            x, y = P[gf][disc, 0], P[gf][disc, 1]
            gd = np.maximum(groove(rr[disc] - 0.72, 0.03), glyph_mask(x, -y, "cross", 0.26, 0.04))
            a = (np.degrees(tt[disc]) / 60.0 + 0.5) % 1.0 - 0.5
            tick = groove(a * np.radians(60) * rr[disc], 0.028) * sstep(0.7, 0.75, rr[disc])
            g[disc] = np.maximum(gd, tick)
        if spoke.any():
            a = (np.degrees(tt[spoke]) / 60.0 + 0.5) % 1.0 - 0.5
            g[spoke] = groove(a * np.radians(60) * rr[spoke], 0.03)
            ch = groove(((rr[spoke] - 0.9) / 0.33) % 1.0 - 0.5, 0.06) * groove(a * np.radians(60) * rr[spoke], 0.07)   # chevrons
            g[spoke] = np.maximum(g[spoke], ch * 0.8)
        if ring.any():
            cells = 24; t01 = (tt[ring] / (2 * np.pi)) % 1.0; c = np.floor(t01 * cells).astype(int)
            x = ((t01 * cells) % 1.0 - 0.5) * (2 * np.pi * rr[ring] / cells); y = rr[ring] - 2.70
            gr = np.zeros(ring.sum(), np.float32)
            for k, name in enumerate(ORDER):
                m = (c % len(ORDER)) == k
                if m.any(): gr[m] = glyph_mask(x[m], y[m], name, 0.085, 0.022)
            g[ring] = gr
        bgl = 0.2 + 0.1 * fbm(P[gf] * 3.0, 2, 4.0)
        lvl = np.maximum(bgl, g)
        base[gf] = mix(mix(np.array([0.28, 0.19, 0.10]), np.array([0.34, 0.24, 0.13]), f1[gf]), np.array([0.92, 0.70, 0.32]), g)
        E[gf] = mix(GLOW, GLOW_CORE, sstep(0.8, 1.0, g)) * lvl[:, None]
        H[gf] = 0.001 * f2[gf] - 0.003 * g; S[gf] = 0.45 + 0.25 * g
    # --- glow panels on the standing stones
    gs = glow & stone
    if gs.any():
        Ps = P[gs]; g = np.zeros(len(Ps), np.float32); idx = np.round(np.degrees(np.arctan2(Ps[:, 1], Ps[:, 0])) / 60.0).astype(int) % 6
        for b in INFO["stone_boxes"]:
            m = idx == b["i"]
            if not m.any(): continue
            yaw = math.radians(b["yaw_deg"]); rx, ry = math.cos(yaw), math.sin(yaw)       # local +X in world
            u = -((Ps[m, 0] - b["origin"][0]) * rx + (Ps[m, 1] - b["origin"][1]) * ry)  # panel faces local -Y: viewer's right = local -X
            zc = 0.5 * (Ps[m, 2].min() + Ps[m, 2].max()); v = Ps[m, 2] - zc
            name = ["eye", "mountain", "steps", "eye", "trident", "hook"][b["i"]]
            sz = min(0.12, 0.3 * (Ps[m, 2].max() - Ps[m, 2].min()))
            g[m] = glyph_mask(u, v, name, sz, 0.024)
        bg = mix(np.array([0.30, 0.32, 0.28]), np.array([0.40, 0.41, 0.36]), f1[gs] * 0.7 + f2[gs] * 0.3)
        base[gs] = mix(bg, np.array([0.90, 0.70, 0.33]), g)
        E[gs] = mix(GLOW, GLOW_CORE, sstep(0.8, 1.0, g)) * g[:, None]
        H[gs] = 0.0015 * f2[gs] - 0.005 * g; S[gs] = 0.3 + 0.35 * g
    return base, H, S, E

# ------------------------------------------------------------------ run per asset
def build_set(prefix, objs, res, look, bevel_r, ao_dist):
    maps = {}
    for k in ("pos", "nrm", "misc", "tnrm", "ao"):
        maps[k] = bake(objs, k, res, bevel_r=bevel_r, ao_dist=ao_dist)
        print("BAKED", prefix, k, flush=True)
    mask = maps["pos"][..., 3] > 0.5
    P, Nn, edge, glow, ao = decode(maps, mask)
    base, H, S, E = look(P, Nn, edge, glow, ao)
    full = lambda a, c: (lambda o: (o.__setitem__(mask, a), o)[1])(np.zeros((res, res, c) if c > 1 else (res, res), np.float32))
    BC = full(base, 3); Hm = full(H, 1); SM = full(S, 1); EM = full(E, 3)
    bevn = maps["tnrm"][..., :3] * 2 - 1
    bevn[~mask] = (0, 0, 1)
    nrm = whiteout(bevn, height_to_normal(Hm, mask)) * 0.5 + 0.5
    files = {}
    for name, arr, cs, alpha in (("BaseColor", BC, "sRGB", None), ("Normal", nrm, "Non-Color", None),
                                 ("MetallicSmoothness", np.zeros_like(BC), "Non-Color", np.clip(SM, 0, 1)), ("Emission", EM, "sRGB", None)):
        p = f"{MASTER}/T_{prefix}_{name}.png"; save_png(arr, p, cs, alpha); shutil.copy(p, f"{RUNTIME}/T_{prefix}_{name}.png"); files[name] = p
    stats = {"res": res, "coverage_px": round(float(mask.mean()), 3), "glow_px": int((maps["misc"][..., 1][mask] > 0.5).sum()),
             "base_mean": BC[mask].mean(0).round(3).tolist(), "emission_max": EM[mask].max(0).round(3).tolist(),
             "smooth_mean": round(float(SM[mask].mean()), 3), "normal_blue_min": round(float(nrm[..., 2][mask].min()), 3),
             "normal_blue_lt_0.5_pct": round(float((nrm[..., 2][mask] < 0.5).mean() * 100), 4),
             "ao_mean": round(float(ao.mean()), 3), "edge_mean": round(float(edge.mean()), 3)}
    return files, stats

def hook(matname, files, glow):
    m = bpy.data.materials[matname]; nt = m.node_tree; N, L = nt.nodes, nt.links
    for n in list(N): N.remove(n)
    out = N.new("ShaderNodeOutputMaterial"); b = N.new("ShaderNodeBsdfPrincipled"); L.new(b.outputs[0], out.inputs[0])
    def tex(key, cs):
        t = N.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(files[key], check_existing=True)
        t.image.colorspace_settings.name = cs; return t
    bc = tex("BaseColor", "sRGB"); L.new(bc.outputs["Color"], b.inputs["Base Color"])
    nm = tex("Normal", "Non-Color"); nn = N.new("ShaderNodeNormalMap"); L.new(nm.outputs["Color"], nn.inputs["Color"]); L.new(nn.outputs[0], b.inputs["Normal"])
    ms = tex("MetallicSmoothness", "Non-Color"); inv = N.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
    L.new(ms.outputs["Alpha"], inv.inputs[1]); L.new(inv.outputs[0], b.inputs["Roughness"]); b.inputs["Metallic"].default_value = 0.0
    if glow:
        em = tex("Emission", "sRGB"); L.new(em.outputs["Color"], b.inputs["Emission Color"]); b.inputs["Emission Strength"].default_value = 2.0

stats = {}
fs, stats["shrine"] = build_set("RuneShrine", [bpy.data.objects["SM_AbilityShrine"]], 1024, look_shrine, 0.02, 0.35)
hook("M_RuneShrine_Stone", fs, False); hook("M_RuneShrine_Glow", fs, True)
fc, stats["circle"] = build_set("RuneCircle", [bpy.data.objects["Dais"], bpy.data.objects["Stones"]], 2048, look_circle, 0.025, 0.6)
hook("M_RuneCircle_Stone", fc, False); hook("M_RuneCircle_Glow", fc, True)
for o in sc.objects: o.hide_render = (o.name == "Dais_Col")
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_mainfile()
json.dump(stats, open(REVIEW + "/rn_textures.json", "w"), indent=1)
print("RESULT " + json.dumps(stats))
