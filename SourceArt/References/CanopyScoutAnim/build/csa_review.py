# JAM-019 review sheets: fixed orthographic cameras, floor with 0.5 m markers, frames as columns, views as rows.
# Blender -b CanopyScoutAnim.blend --factory-startup -P csa_review.py -- ACTION OUTDIR f0,f1,... [views] [res]
import bpy, sys, os, math
sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
import bx_review
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
act_name, out_dir, frames = a[0], a[1], [int(x) for x in a[2].split(",")]
views = a[3].split(",") if len(a) > 3 else ["front", "side", "threeq"]
res = int(a[4]) if len(a) > 4 else 300
follow = "--follow" in a
OPT = {k[2:].split("=")[0]: (k.split("=")[1] if "=" in k else "1") for k in a if k.startswith("--")}
a = [x for x in a if not x.startswith("--")]
views = a[3].split(",") if len(a) > 3 else ["front", "side", "threeq"]
res = int(a[4]) if len(a) > 4 else 300
os.makedirs(out_dir, exist_ok=True)
arm = bpy.data.objects["Female"]; mesh = bpy.data.objects["CSA_ScoutMesh"]
act = bpy.data.actions[act_name]; arm.animation_data.action = act
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x = sc.render.resolution_y = res
sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
mesh.color = (0.85, 0.80, 0.72, 1)
_rg = bpy.data.objects.get("CSA_RopeGuide")
if _rg: _rg.hide_render = True
def box(name, loc, dim, col):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = name; o.dimensions = dim; o.color = col; return o
box("FLOOR", (0, -1.0, -0.012), (3.0, 6.0, 0.02), (0.30, 0.33, 0.36, 1))
for i in range(-6, 3):
    box("MARK%d" % i, (0, i * 0.5, -0.0015), (3.0, 0.012, 0.002), (0.9, 0.2, 0.15, 1) if i % 2 == 0 else (0.95, 0.75, 0.2, 1))
box("MARKX", (0, -1.0, -0.0015), (0.012, 6.0, 0.002), (0.2, 0.5, 0.95, 1))
LEDGE = None
BLK = None
if "catch" in OPT:   # JAM-029: ledge block moves in clip space per frame (action prop jam029_block = [[wall_y, top_z], ...]); floor hidden (the real ground is far below)
    import json as _j
    BLK = _j.loads(act["jam029_block"])
    for o in [o for o in bpy.data.objects if o.name.startswith("MARK") or o.name == "FLOOR"]: o.hide_render = True
    LEDGE = box("LEDGE", (0, -0.17 - 1.0, 0.3), (2.4, 2.0, 3.0), (0.55, 0.50, 0.45, 1))
    LEDGE_TOP = box("LEDGETOP", (0, -0.17 - 1.0, 1.8), (2.4, 2.0, 0.004), (0.9, 0.2, 0.15, 1))
if "ledge" in OPT:   # JAM-019 Batch 3: wall face y = -0.17, top z = 1.80 (PlayerLedgeClimb hangOffsetFromWall / hangHeight)
    LEDGE = box("LEDGE", (0, -0.17 - 1.0, 0.9), (2.4, 2.0, 1.8), (0.55, 0.50, 0.45, 1))
if "wall" in OPT:    # JAM-028: wall-run plane x = wall (Blender; + = character's left), 2 cm slab behind the plane, 1 m grid lines
    wx = float(OPT["wall"]); sg = 1 if wx > 0 else -1
    box("WALL", (wx + sg * 0.01, -0.5, 1.2), (0.02, 4.0, 2.4), (0.62, 0.52, 0.42, 1))
    for i in range(0, 5):
        box("WALLZ%d" % i, (wx - sg * 0.0005, -0.5, i * 0.5), (0.001, 4.0, 0.008), (0.2, 0.5, 0.95, 1))
    for i in range(-5, 4):
        box("WALLY%d" % i, (wx - sg * 0.0005, i * 0.5, 1.2), (0.001, 0.008, 2.4), (0.9, 0.2, 0.15, 1))
if "box" in OPT:     # Batch 4 vault box: top 0.90, near face y -0.95, far face -1.45, half width 0.60
    box("VBOX", (0, -1.20, 0.45), (1.2, 0.5, 0.9), (0.55, 0.50, 0.45, 1))
cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"
DIRS = {"front": Vector((0, -1, 0.05)), "side": Vector((-1, 0, 0.05)), "threeq": Vector((-0.8, -1, 0.45)), "back": Vector((0, 1, 0.1)),
        "top": Vector((0.001, 0.001, 1)), "left": Vector((1, 0, 0.05)), "threeqb": Vector((-0.8, 1, 0.45)), "closeb": Vector((-0.5, 1, 0.7)), "threeqL": Vector((0.8, -1, 0.45))}
pbH = arm.pose.bones["CC_Base_Hip"]
paths, labels = [], []
for v in views:
    for f in frames:
        sc.frame_set(f)
        if LEDGE is not None and "climbcomp" in OPT:   # block rises in clip space by 0.163 x the hips' rise (cancels the code's Y scale)
            sc.frame_set(0); z0 = (arm.matrix_world @ pbH.head).z; sc.frame_set(f)
            LEDGE.location.z = 0.9 + 0.1628 * ((arm.matrix_world @ pbH.head).z - z0)
        if BLK is not None:
            wy, tz = BLK[min(f, len(BLK) - 1)]
            LEDGE.location = (0, wy - 1.0, tz - 1.5); LEDGE_TOP.location = (0, wy - 1.0, tz - 0.001)
        hip = arm.matrix_world @ pbH.head
        if follow or v != "side":
            c = Vector((hip.x, hip.y, 0.85))
        else:
            c = Vector((0, -1.0, 0.85))
        span = float(OPT.get("span", 2.1 if (follow or v != "side") else 3.4))
        if "cz" in OPT: c.z = float(OPT["cz"]) if "climbcomp" not in OPT else hip.z + float(OPT["cz"]) - 0.95
        if v == "top": c.z = 0.5
        d = DIRS[v].normalized()
        cam.data.ortho_scale = span
        cam.location = c + d * 8.0
        cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        cam.data.clip_start, cam.data.clip_end = 0.1, 30
        p = os.path.join(out_dir, "%s_%s_f%02d.png" % (act_name, v, f))
        sc.render.filepath = p; bpy.ops.render.render(write_still=True)
        paths.append(p); labels.append("%s f%d" % (v, f))
sheet = bx_review._tile(paths, len(views), len(frames), os.path.join(out_dir, "%s_sheet.png" % act_name), labels)
for p in paths: os.remove(p)
print("RESULT", sheet)
