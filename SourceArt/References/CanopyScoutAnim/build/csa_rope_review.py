# JAM-022 review sheets: fixed orthographic cameras centred on the rope grip, rope guide visible, frames as columns, views as rows.
# Blender -b CanopyScoutAnim.blend --factory-startup -P csa_rope_review.py -- ACTION OUTDIR f0,f1,... [views] [res] [span] [cz]
import bpy, sys, os
sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
import bx_review
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
act_name, out_dir, frames = a[0], a[1], [int(x) for x in a[2].split(",")]
views = a[3].split(",") if len(a) > 3 else ["front", "side", "threeq"]
res = int(a[4]) if len(a) > 4 else 300
span = float(a[5]) if len(a) > 5 else 2.6
cz = float(a[6]) if len(a) > 6 else 1.15
os.makedirs(out_dir, exist_ok=True)
arm = bpy.data.objects["Female"]; mesh = bpy.data.objects["CSA_ScoutMesh"]; rope = bpy.data.objects.get("CSA_RopeGuide")
act = bpy.data.actions[act_name]; arm.animation_data.action = act
grip = act.get("jam022_grip_blender", [0, 0, 1.9])
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x = sc.render.resolution_y = res
sc.render.image_settings.file_format = "PNG"; sc.view_settings.view_transform = "Standard"
sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "OBJECT"; sh.show_shadows = False; sh.show_cavity = True
sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.color = (0.62, 0.66, 0.72)
mesh.color = (0.85, 0.80, 0.72, 1)
if rope: rope.hide_render = act_name in ("CanopyScout_RopeReachAir",) ; rope.color = (0.45, 0.28, 0.10, 1)
cam = bpy.data.objects.new("RCam", bpy.data.cameras.new("RCam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"; cam.data.ortho_scale = span
DIRS = {"front": Vector((0, -1, 0.0)), "side": Vector((-1, 0, 0.0)), "threeq": Vector((-0.8, -1, 0.35)), "back": Vector((0, 1, 0.0)),
        "top": Vector((0.001, 0.001, 1)), "left": Vector((1, 0, 0.0)), "hand": Vector((-0.6, -1, 0.25)), "handR": Vector((0.9, 0.4, 0.1)), "under": Vector((-0.4, -0.5, -1))}
paths, labels = [], []
for v in views:
    for f in frames:
        sc.frame_set(f)
        c = Vector((0, grip[1], cz))
        if v.startswith("hand") or v == "under":
            c = Vector(grip); cam.data.ortho_scale = 0.42
        else:
            cam.data.ortho_scale = span
        d = DIRS[v].normalized()
        cam.location = c + d * 8.0
        cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        cam.data.clip_start, cam.data.clip_end = 0.1, 30
        p = os.path.join(out_dir, "%s_%s_f%02d.png" % (act_name, v, f))
        sc.render.filepath = p; bpy.ops.render.render(write_still=True)
        paths.append(p); labels.append("%s f%d" % (v, f))
sheet = bx_review._tile(paths, len(views), len(frames), os.path.join(out_dir, "%s_sheet.png" % act_name), labels)
for p in paths: os.remove(p)
print("RESULT", sheet)
