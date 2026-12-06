# JAM-073 tutorial rock kit: shared helpers (Blender 4.4.1, headless).
# - bk_material(): Blender approximation of BK_StandardLayer (Assets/BK/Pure_Common/Shaders/BK_StandardLayer.shader):
#   albedo = MainTex(UV0) * triplanar(LayerAlbedo, world * Tiling2), then lerp to triplanar(DetailAlbedo = Moss, world * Tiling)
#   by BlendAlpha = saturate(N.z_world + LayerPower) ^ LayerThreshold  (Unity N.y == Blender N.z).
# - render_views() / tile(): orthographic front / side / three-quarter / top cells on neutral grey, composed with numpy.
import bpy, os, math
import numpy as np
from mathutils import Vector

BK = "/Users/lewis/Documents/GameJam2026/Assets/BK/PureNature_Jungle"
CLIFF_TEX = BK + "/Models/Cliff/Textures"
ROCK_TEX = BK + "/Models/Rocks/Textures"
SURF_TEX = BK + "/Textures/Surfaces"

# Values copied from the BK .mat files (read-only).
BK_MATS = {
    "JungleCliff": dict(a=CLIFF_TEX + "/JungleCliff_0_a.png", n=CLIFF_TEX + "/JungleCliff_0_n.png", m=CLIFF_TEX + "/JungleCliff_0_mask.png",
                        layer=CLIFF_TEX + "/JungleCliff_detail_a.png", tiling2=0.07, moss=SURF_TEX + "/Moss_a.png", tiling=1.0, power=0.5, thr=50.0),
    "JungleCliff 2": dict(a=CLIFF_TEX + "/JungleCliff_2_a.png", n=CLIFF_TEX + "/JungleCliff_2_n.png", m=CLIFF_TEX + "/JungleCliff_2_mask.png",
                          layer=CLIFF_TEX + "/JungleCliff_detail_a.png", tiling2=0.07, moss=SURF_TEX + "/Moss_a.png", tiling=1.0, power=0.5, thr=50.0),
    "JungleCliff 4": dict(a=CLIFF_TEX + "/JungleCliff_4_a.png", n=CLIFF_TEX + "/JungleCliff_4_n.png", m=CLIFF_TEX + "/JungleCliff_4_mask.png",
                          layer=CLIFF_TEX + "/JungleCliff_detail_a.png", tiling2=0.07, moss=SURF_TEX + "/Moss_a.png", tiling=1.0, power=0.221, thr=50.0),
    "JungleBoulder_1": dict(a=ROCK_TEX + "/JungleBoulder_1_a.png", n=ROCK_TEX + "/JungleBoulder_1_n.png", m=ROCK_TEX + "/JungleBoulder_1_mask.png",
                            layer=CLIFF_TEX + "/JungleCliff_detail_a.png", tiling2=0.07, moss=SURF_TEX + "/Moss_a.png", tiling=0.05, power=0.5, thr=50.0),
    "JungleBoulder_3": dict(a=ROCK_TEX + "/JungleBoulder_3_a.png", n=ROCK_TEX + "/JungleBoulder_3_n.png", m=ROCK_TEX + "/JungleBoulder_3_mask.png",
                            layer=CLIFF_TEX + "/JungleCliff_detail_a.png", tiling2=0.07, moss=SURF_TEX + "/Moss_a.png", tiling=0.05, power=0.5, thr=50.0),
    "Block_2": dict(a=ROCK_TEX + "/Block_2_a.png", n=ROCK_TEX + "/Block_2_n.png", m=ROCK_TEX + "/Block_2_mask.png",
                    layer=None, tiling2=1.0, moss=SURF_TEX + "/Moss_a.png", tiling=0.2, power=0.711, thr=18.8),
}

_img_cache = {}


def _img(path, data=False):
    key = (path, data)
    if key not in _img_cache:
        im = bpy.data.images.load(path, check_existing=True)
        if data:
            im.colorspace_settings.name = "Non-Color"
        _img_cache[key] = im
    return _img_cache[key]


def bk_material(name, key):
    """Material named `name` approximating the BK material `key` (BK_MATS)."""
    p = BK_MATS[key]
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    N = nt.nodes.new
    L = nt.links.new
    out = N("ShaderNodeOutputMaterial")
    bsdf = N("ShaderNodeBsdfPrincipled")
    L(bsdf.outputs["BSDF"], out.inputs["Surface"])
    uv = N("ShaderNodeTexCoord")
    geo = N("ShaderNodeNewGeometry")
    base = N("ShaderNodeTexImage"); base.image = _img(p["a"])
    L(uv.outputs["UV"], base.inputs["Vector"])
    nrm = N("ShaderNodeTexImage"); nrm.image = _img(p["n"], True)
    L(uv.outputs["UV"], nrm.inputs["Vector"])
    nmap = N("ShaderNodeNormalMap"); L(nrm.outputs["Color"], nmap.inputs["Color"])
    L(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    mask = N("ShaderNodeTexImage"); mask.image = _img(p["m"], True)
    L(uv.outputs["UV"], mask.inputs["Vector"])

    def tri(path, scale):
        m = N("ShaderNodeVectorMath"); m.operation = "SCALE"; m.inputs["Scale"].default_value = scale
        L(geo.outputs["Position"], m.inputs[0])
        t = N("ShaderNodeTexImage"); t.image = _img(path); t.projection = "BOX"; t.projection_blend = 0.3
        L(m.outputs["Vector"], t.inputs["Vector"])
        return t

    col = base.outputs["Color"]
    if p["layer"]:
        lay = tri(p["layer"], p["tiling2"])
        mul = N("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"; mul.inputs["Factor"].default_value = 1.0
        L(col, mul.inputs[6]); L(lay.outputs["Color"], mul.inputs[7]); col = mul.outputs[2]
    moss = tri(p["moss"], p["tiling"])
    # BlendAlpha = saturate(Nz + power) ^ thr   (normal-mapped world normal)
    sep = N("ShaderNodeSeparateXYZ"); L(nmap.outputs["Normal"], sep.inputs[0])
    add = N("ShaderNodeMath"); add.operation = "ADD"; add.use_clamp = True; add.inputs[1].default_value = p["power"]
    L(sep.outputs["Z"], add.inputs[0])
    pw = N("ShaderNodeMath"); pw.operation = "POWER"; pw.inputs[1].default_value = max(p["thr"], 0.001)
    L(add.outputs[0], pw.inputs[0])
    mix = N("ShaderNodeMix"); mix.data_type = "RGBA"
    L(pw.outputs[0], mix.inputs["Factor"]); L(col, mix.inputs[6]); L(moss.outputs["Color"], mix.inputs[7])
    L(mix.outputs[2], bsdf.inputs["Base Color"])
    # smoothness = mask.a * 0.5 (SmoothnessPower) -> roughness = 1 - that
    sm = N("ShaderNodeMath"); sm.operation = "MULTIPLY_ADD"; sm.inputs[1].default_value = -0.5; sm.inputs[2].default_value = 1.0
    L(mask.outputs["Alpha"], sm.inputs[0]); L(sm.outputs[0], bsdf.inputs["Roughness"])
    return mat


# ---------------------------------------------------------------- rendering

VIEWS = {  # direction FROM target TO camera (Blender: -Y is front)
    "front": Vector((0, -1, 0)),
    "side": Vector((1, 0, 0)),
    "threequarter": Vector((1, -1, 0.75)).normalized(),
    "top": Vector((0, 0, 1)),
    "front_u": Vector((0, 1, 0)),                       # Unity -Z face (the kit's gameplay face) = Blender +Y
    "threequarter_u": Vector((-1, 1, 0.75)).normalized(),
}


def setup_render(res=384, engine_pref=("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES")):
    sc = bpy.context.scene
    for e in engine_pref:
        try:
            sc.render.engine = e
            break
        except TypeError:
            continue
    if sc.render.engine == "CYCLES":
        sc.cycles.samples = 32
    else:
        try:
            sc.eevee.taa_render_samples = 32
        except Exception:
            pass
    sc.render.resolution_x = sc.render.resolution_y = res
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.get("TR_Grey") or bpy.data.worlds.new("TR_Grey")
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.18, 0.18, 0.18, 1)
    bg.inputs["Strength"].default_value = 1.0
    sc.world = w
    if "TR_Sun" not in bpy.data.objects:
        ld = bpy.data.lights.new("TR_Sun", "SUN"); ld.energy = 3.5; ld.angle = math.radians(8)
        so = bpy.data.objects.new("TR_Sun", ld); sc.collection.objects.link(so)
        so.rotation_euler = (math.radians(50), 0, math.radians(-35))
    if "TR_Cam" not in bpy.data.objects:
        cd = bpy.data.cameras.new("TR_Cam"); cd.type = "ORTHO"; cd.clip_start = 0.01; cd.clip_end = 1000
        co = bpy.data.objects.new("TR_Cam", cd); sc.collection.objects.link(co)
    sc.camera = bpy.data.objects["TR_Cam"]
    return sc


def world_bbox(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx, pts


def render_views(objs, out_prefix, views=("front", "side", "threequarter", "top"), margin=1.12, persp_eye=None):
    """Render each view of `objs` (others hidden) to out_prefix_<view>.png; returns paths."""
    sc = bpy.context.scene
    cam = bpy.data.objects["TR_Cam"]
    keep = set(objs) | {cam, bpy.data.objects["TR_Sun"]}
    hidden = []
    for o in sc.objects:
        if o not in keep and not o.hide_render:
            o.hide_render = True; hidden.append(o)
    mn, mx, pts = world_bbox(objs)
    c = (mn + mx) / 2
    paths = []
    for v in views:
        d = VIEWS[v]
        cam.data.type = "ORTHO"
        rot = d.to_track_quat("Z", "Y").to_euler() if v != "top" else (0, 0, 0)
        cam.rotation_euler = rot
        diag = (mx - mn).length
        cam.location = c + d * (diag * 2 + 5)
        bpy.context.view_layer.update()
        inv = cam.matrix_world.inverted()
        lp = [inv @ p for p in pts]
        w = max(p.x for p in lp) - min(p.x for p in lp); h = max(p.y for p in lp) - min(p.y for p in lp)
        cam.data.ortho_scale = max(w, h) * margin
        cx = (max(p.x for p in lp) + min(p.x for p in lp)) / 2; cy = (max(p.y for p in lp) + min(p.y for p in lp)) / 2
        cam.location = cam.matrix_world @ Vector((cx, cy, 0))
        sc.render.filepath = f"{out_prefix}_{v}.png"
        bpy.ops.render.render(write_still=True)
        paths.append(sc.render.filepath)
    for o in hidden:
        o.hide_render = False
    return paths


def label_cell(text_lines, out_path, res=384):
    """Render a cell with white text on dark grey (Blender text object, ortho)."""
    sc = bpy.context.scene
    cam = bpy.data.objects["TR_Cam"]
    hidden = [o for o in sc.objects if not o.hide_render and o.name not in ("TR_Cam",)]
    for o in hidden:
        o.hide_render = True
    td = bpy.data.curves.new("TR_Label", "FONT"); td.body = "\n".join(text_lines); td.size = 0.085; td.space_line = 1.1
    to = bpy.data.objects.new("TR_Label", td); sc.collection.objects.link(to)
    mat = bpy.data.materials.get("TR_LabelMat") or bpy.data.materials.new("TR_LabelMat")
    mat.use_nodes = True
    nt = mat.node_tree; nt.nodes.clear()
    em = nt.nodes.new("ShaderNodeEmission"); em.inputs["Strength"].default_value = 1.0; em.inputs["Color"].default_value = (0.95, 0.95, 0.95, 1)
    o = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(em.outputs[0], o.inputs["Surface"])
    td.materials.append(mat)
    to.location = (1000 - 0.45, 1000 + 0.4, 0)
    cam.data.type = "ORTHO"; cam.data.ortho_scale = 1.0
    cam.rotation_euler = (0, 0, 0); cam.location = (1000, 1000, 10)
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(to); bpy.data.curves.remove(td)
    for o in hidden:
        o.hide_render = False
    return out_path


def tile(rows, out):
    """rows: list of lists of PNG paths (same size). Writes one sheet with 4 px gutters."""
    imgs = []
    for r in rows:
        line = []
        for p in r:
            im = bpy.data.images.load(p)
            w, h = im.size
            a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a)
            line.append(a.reshape(h, w, 4))
            bpy.data.images.remove(im)
        imgs.append(line)
    h, w = imgs[0][0].shape[:2]
    g = 4
    H = len(imgs) * (h + g) + g; W = max(len(r) for r in imgs) * (w + g) + g
    sheet = np.full((H, W, 4), 0.08, np.float32); sheet[..., 3] = 1
    for i, r in enumerate(imgs):
        for j, a in enumerate(r):
            y0 = H - (i + 1) * (h + g)  # numpy rows bottom-up in Blender pixel order
            x0 = g + j * (w + g)
            sheet[y0:y0 + h, x0:x0 + w] = a
    im = bpy.data.images.new("TR_Sheet", W, H, alpha=False)
    im.pixels.foreach_set(sheet.ravel())
    im.filepath_raw = out; im.file_format = "PNG"; im.save()
    bpy.data.images.remove(im)
    return out
