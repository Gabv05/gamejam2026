# JAM-079 TR_FallenLog review: silhouette overlay vs the placeholder (survey numbers) with terrain profile, clearance and
# swing-arc lines; material renders; UV checker; bx_review sheet; bx_audit delivery gate (profile game).
# blender -b SourceArt/Blender/TutorialProps.blend --factory-startup --python-exit-code 1 -P fl_review.py -- <out_dir>
import bpy, sys, os, math, json
import numpy as np
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view
HERE = os.path.dirname(__file__)
sys.path.insert(0, HERE)
sys.path.insert(0, "/private/tmp/claude-501/s/306865719138/scratchpad/bxpatch")       # bx_review with a 4.4 media_type guard
sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
import tr_common as C
import bx_audit, bx_review

OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT + "/_cells", exist_ok=True)
log = bpy.data.objects["TR_FallenLog"]; wrap = bpy.data.objects["TR_FallenLog_RopeWrap"]
ANCHOR = Vector((-383.6, 40.6, 319.0))


def U2B(x, y, z):
    return Vector((-x, -z, y))


# ---------------------------------------------------------------- 1. delivery gate
gate = bx_audit.deliverable([log, wrap], profile="game")
topo = {o.name: bx_audit.verdict(bx_audit.audit(o, evaluated=True), deforming=False) for o in (log, wrap)}
json.dump(dict(gate=gate, topology=topo), open(OUT + "/fl_gate.json", "w"), indent=1, default=str)
print("GATE", json.dumps(dict(passed=gate["pass"], errors=gate["errors"], warnings=gate["warnings"])))
print("TOPO", json.dumps(topo, default=str)[:1500])

# ---------------------------------------------------------------- placeholder (from the scene survey, local to the anchor)
ph = []
for cx, cy, r, ln in ((-398.75, 41.5, 0.725, 9.5), (-389.5, 41.35, 0.6, 9.0), (-380.5, 41.1, 0.5, 9.0), (-373.6, 41.0, 0.4, 4.8)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=r, depth=ln, location=U2B(cx - ANCHOR.x, cy - ANCHOR.y, 0), rotation=(0, math.pi / 2, 0))
    ph.append(bpy.context.active_object)
C.setup_render(400)
sc = bpy.context.scene
cam = bpy.data.objects["TR_Cam"]; sun = bpy.data.objects["TR_Sun"]
sun.rotation_euler = (math.radians(55), 0, math.radians(160))


def place_cam(center_u, d_u, scale, rx, ry):
    """center_u, d_u in Unity space (d = from target to camera)."""
    sc.render.resolution_x, sc.render.resolution_y = rx, ry
    d = U2B(*d_u).normalized()
    cam.data.type = "ORTHO"; cam.data.ortho_scale = scale
    cam.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
    cam.location = U2B(*center_u) + d * 80
    bpy.context.view_layer.update()


def render(objs, path, transparent=False):
    keep = set(objs) | {cam, sun}
    for o in sc.objects:
        o.hide_render = o not in keep
    sc.render.film_transparent = transparent
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(path); w, h = im.size
    a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im)
    return a.reshape(h, w, 4)


def px(p_u):
    """Unity-local point -> pixel (x, y from bottom) for the current camera."""
    c = world_to_camera_view(sc, cam, U2B(*p_u))
    return c.x * sc.render.resolution_x, c.y * sc.render.resolution_y


def line(img, a, b, col, w=1):
    (x0, y0), (x1, y1) = px(a), px(b)
    n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
    h, W = img.shape[:2]
    for t in np.linspace(0, 1, n):
        x = int(round(x0 + (x1 - x0) * t)); y = int(round(y0 + (y1 - y0) * t))
        if not (0 <= x < W and 0 <= y < h):
            continue
        img[max(0, y - w):min(h, y + w + 1), max(0, x - w):min(W, x + w + 1), :3] = col


def save(img, path):
    h, w = img.shape[:2]
    im = bpy.data.images.new("tmp", w, h, alpha=False); im.pixels.foreach_set(img.ravel()); im.filepath_raw = path; im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)
    return path


def overlay(view, center, d, scale, rx, ry, extra):
    place_cam(center, d, scale, rx, ry)
    ml = render([log, wrap], f"{OUT}/_cells/m_log_{view}.png", True)[..., 3]
    mp = render(ph, f"{OUT}/_cells/m_ph_{view}.png", True)[..., 3]
    img = np.zeros((ry, rx, 4), np.float32); img[..., 3] = 1; img[..., :3] = 0.12
    img[mp > 0.5, :3] = (0.75, 0.1, 0.6)                 # placeholder only: magenta
    img[ml > 0.5, :3] = (0.2, 0.75, 0.25)                # log: green
    img[(ml > 0.5) & (mp > 0.5), :3] = (0.55, 0.65, 0.55)  # both: grey-green
    extra(img)
    return save(img, f"{OUT}/overlay_{view}.png"), float((ml > 0.5).sum()), float((mp > 0.5).sum()), float(((ml > 0.5) & (mp > 0.5)).sum())


TERRAIN = [(-405, 119.9), (-402.5, 98.99), (-400, 43.06), (-397.5, 24.2), (-377.5, 24.2), (-375, 35.85), (-372.5, 44.85), (-370, 50.71), (-367.5, 53.28), (-365, 54.81)]


def front_extra(img):
    for (xa, ya), (xb, yb) in zip(TERRAIN, TERRAIN[1:]):
        line(img, (xa - ANCHOR.x, ya - ANCHOR.y, 0), (xb - ANCHOR.x, yb - ANCHOR.y, 0), (0.95, 0.95, 0.95))
    line(img, (-22, -0.3, 0), (16, -0.3, 0), (1.0, 0.25, 0.2))                        # clearance limit
    line(img, (0, 0, 0), (0, -6, 0), (1.0, 0.9, 0.1))                                  # rope at rest
    for x in (-403.5, -371.2):
        line(img, (x - ANCHOR.x, -2.5, 0), (x - ANCHOR.x, 4.5, 0), (0.3, 0.6, 1.0))    # bank / cliff span marks


def side_extra(img):
    line(img, (0, -0.3, -6), (0, -0.3, 6), (1.0, 0.25, 0.2))
    for deg in (-75, -45, 0, 45, 75):
        a = math.radians(deg)
        line(img, (0, 0, 0), (0, -6 * math.cos(a), 6 * math.sin(a)), (1.0, 0.9, 0.1))


res = {}
res["front"] = overlay("front", (-3.2, 1.0, 0), (0, 0, -1), 40, 2000, 520, front_extra)
place_cam((0, 0, 0), (1, 0, 0), 1, 10, 10)
res["side_anchor"] = overlay("side_anchor", (0, 0.2, 0), (1, 0, 0), 12, 900, 900, side_extra)
print("OVERLAY", json.dumps(res))

# ---------------------------------------------------------------- material renders
for o in ph:
    bpy.data.objects.remove(o)
shots = [("front_full", (-3.2, 1.2, 0), (0, 0.05, -1), 38, 1900, 480),
         ("threequarter_full", (-3.2, 1.2, 0), (0.55, 0.45, -1), 38, 1900, 760),
         ("top_full", (-3.2, 1.2, 0), (0, 1, -0.001), 38, 1900, 400),
         ("root_close", (-18.8, 1.2, 0), (-0.6, 0.35, -1), 5.5, 700, 700),
         ("anchor_close", (0, 0.6, 0), (0.25, 0.1, -1), 2.2, 700, 700),
         ("anchor_below", (0, 0.4, 0), (0.15, -0.85, -0.5), 2.6, 700, 700),
         ("break_close", (13.6, 0.8, 0), (0.7, 0.3, -1), 3.6, 700, 700)]
paths = {}
for name, c, d, s, rx, ry in shots:
    place_cam(c, d, s, rx, ry)
    render([log, wrap], f"{OUT}/mat_{name}.png")
    paths[name] = f"{OUT}/mat_{name}.png"

# ---------------------------------------------------------------- UV checker (numbered grid; 1 tile = one bark tile)
grid = bpy.data.images.new("FL_Grid", 1024, 2048); grid.generated_type = "COLOR_GRID"
cm = bpy.data.materials.new("FL_Checker"); cm.use_nodes = True
nt = cm.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
t = nt.nodes.new("ShaderNodeTexImage"); t.image = grid; nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
keep = log.data.materials[0]; log.data.materials[0] = cm
for name, c, d, s, rx, ry in (("uv_anchor", (0, 0.8, 0), (0.35, 0.25, -1), 6, 700, 700), ("uv_root", (-17.5, 1.3, 0), (-0.5, 0.4, -1), 7, 700, 700),
                              ("uv_break", (12.5, 0.8, 0), (0.6, 0.4, -1), 5, 700, 700)):
    place_cam(c, d, s, rx, ry)
    render([log], f"{OUT}/{name}.png")
log.data.materials[0] = keep

# ---------------------------------------------------------------- bx_review sheets (whole asset, and the wrap)
bx_review.review([log, wrap], OUT + "/bx_log", views=("front", "right", "threequarter", "back"), modes=("silhouette", "matcap", "wire"), res=400)
bx_review.review([wrap], OUT + "/bx_wrap", views=("front", "right", "threequarter", "back"), modes=("matcap", "wire"), res=400)
print("RESULT done", json.dumps(paths))
