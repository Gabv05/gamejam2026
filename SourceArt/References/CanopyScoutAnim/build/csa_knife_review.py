# JAM-033 knife review sheets: fixed orthographic cameras (csa_review.py framing), placeholder knife (CSA_KnifePlaceholder, bone-parented),
# knife tip path: all frames thin grey, hit-window frames thick red with a dot per frame. Frames as columns, views as rows.
# Blender -b WORK.blend --factory-startup --python-exit-code 1 -P csa_knife_review.py -- ACTION OUTDIR f0,f1,... [views] [res] [--hit=a,b] [--tip=0.2657] [--span=2.1] [--pz=1.0] [--px=] [--py=] [--follow]
import bpy, sys, os, math
sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
import bx_review
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
OPT = {k[2:].split("=")[0]: (k.split("=")[1] if "=" in k else "1") for k in a if k.startswith("--")}
a = [x for x in a if not x.startswith("--")]
act_name, out_dir, frames = a[0], a[1], [int(x) for x in a[2].split(",")]
views = a[3].split(",") if len(a) > 3 else ["front", "side", "threeq"]
res = int(a[4]) if len(a) > 4 else 300
os.makedirs(out_dir, exist_ok=True)
arm = bpy.data.objects["Female"]; mesh = bpy.data.objects["CSA_ScoutMesh"]; knife = bpy.data.objects["CSA_KnifePlaceholder"]
act = bpy.data.actions[act_name]; arm.animation_data.action = act
n = int(act["jam019_frames"]); TIP = float(OPT.get("tip", 0.2657))
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x = sc.render.resolution_y = res
sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
mesh.color = (0.85, 0.80, 0.72, 1); knife.color = (0.12, 0.12, 0.16, 1); knife.hide_render = False
for o in bpy.data.objects:
    if o.name.startswith("CSA_RopeGuide"): o.hide_render = True
def box(name, loc, dim, col):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = name; o.dimensions = dim; o.color = col; return o
air = "air" in OPT
if not air:
    box("FLOOR", (0, -1.0, -0.012), (3.0, 6.0, 0.02), (0.30, 0.33, 0.36, 1))
    for i in range(-6, 3):
        box("MARK%d" % i, (0, i * 0.5, -0.0015), (3.0, 0.012, 0.002), (0.9, 0.2, 0.15, 1) if i % 2 == 0 else (0.95, 0.75, 0.2, 1))
    box("MARKX", (0, -1.0, -0.0015), (0.012, 6.0, 0.002), (0.2, 0.5, 0.95, 1))
# tip path
tips = []
for f in range(n + 1):
    sc.frame_set(f); bpy.context.view_layer.update()
    tips.append(knife.matrix_world @ Vector((0, TIP, 0)))
hit = [int(x) for x in OPT["hit"].split(",")] if "hit" in OPT else None
def tube(name, pts, rad, col):
    cu = bpy.data.curves.new(name, "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = rad; cu.bevel_resolution = 2
    sp = cu.splines.new("POLY"); sp.points.add(len(pts) - 1)
    for i, p in enumerate(pts): sp.points[i].co = (p.x, p.y, p.z, 1)
    o = bpy.data.objects.new(name, cu); sc.collection.objects.link(o); o.color = col; return o
tube("TIPALL", tips, 0.0025, (0.35, 0.35, 0.40, 1))
if hit:
    tube("TIPHIT", tips[hit[0]:hit[1] + 1] if hit[1] > hit[0] else tips[hit[0]:hit[0] + 2], 0.006, (0.95, 0.12, 0.10, 1))
    for f in range(hit[0], hit[1] + 1):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.014, location=tips[f]); bpy.context.object.color = (1.0, 0.85, 0.1, 1)
cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"
DIRS = {"front": Vector((0, -1, 0.05)), "side": Vector((-1, 0, 0.05)), "threeq": Vector((-0.8, -1, 0.45)), "back": Vector((0, 1, 0.1)),
        "top": Vector((0.001, 0.001, 1)), "left": Vector((1, 0, 0.05)), "threeqb": Vector((-0.8, 1, 0.45)), "threeqL": Vector((0.8, -1, 0.45)),
        "high": Vector((-0.5, -1, 1.2))}
pbH = arm.pose.bones["CC_Base_Hip"]
paths, labels = [], []
for v in views:
    for f in frames:
        sc.frame_set(f)
        hip = arm.matrix_world @ pbH.head
        c = Vector((float(OPT.get("px", 0.0)), float(OPT.get("py", -0.1)), float(OPT.get("pz", 1.05))))
        cam.data.ortho_scale = float(OPT.get("span", 2.2))
        if v == "top": c.z = 0.8
        d = DIRS[v].normalized()
        cam.location = c + d * 8.0
        cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        cam.data.clip_start, cam.data.clip_end = 0.1, 30
        p = os.path.join(out_dir, "%s_%s_f%02d.png" % (act_name, v, f))
        sc.render.filepath = p; bpy.ops.render.render(write_still=True)
        tag = " HIT" if hit and hit[0] <= f <= hit[1] else ""
        paths.append(p); labels.append("%s f%d%s" % (v, f, tag))
sheet = bx_review._tile(paths, len(views), len(frames), os.path.join(out_dir, "%s_sheet.png" % act_name), labels)
for p in paths: os.remove(p)
print("RESULT", sheet)
