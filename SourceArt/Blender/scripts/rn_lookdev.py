# JAM-084 textured look-dev sheet (EEVEE, neutral sun + grey sky, Standard view transform).
#   Blender -b Runes.blend --factory-startup --python-exit-code 1 -P rn_lookdev.py -- <out.png>
# Renders in a temporary scene; the file's own scene is untouched and the file is not saved.
import bpy, sys, math, numpy as np, os
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
src = bpy.context.scene
sc = bpy.data.scenes.new("LookDev")
for o in src.objects:
    if o.type == "MESH" and o.name != "Dais_Col": sc.collection.objects.link(o)
try: sc.render.engine = "BLENDER_EEVEE_NEXT"
except TypeError: sc.render.engine = "BLENDER_EEVEE"
sc.view_settings.view_transform = "Standard"
w = bpy.data.worlds.new("LD"); w.use_nodes = True
bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND"); bg.inputs[0].default_value = (0.42, 0.44, 0.48, 1); bg.inputs[1].default_value = 0.9
sc.world = w
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sun.data.energy = 3.2; sun.data.angle = math.radians(8)
sun.rotation_euler = (math.radians(48), 0, math.radians(-35)); sc.collection.objects.link(sun)
# 2.43 m reference capsule (player at 1.3x), grey
bpy.ops.mesh.primitive_cylinder_add(radius=0.4, depth=2.43, location=(0, 0, 0)); cap = bpy.context.active_object
for c in list(cap.users_collection): c.objects.unlink(cap)
cm = bpy.data.materials.new("Cap"); cm.diffuse_color = (0.2, 0.35, 0.8, 1); cap.data.materials.append(cm)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
sc.render.resolution_x, sc.render.resolution_y = 640, 480
tiles = []
def shot(target, dist, yaw, pitch, lens=50, cap_at=None):
    if cap_at is not None:
        if cap.name not in sc.collection.objects: sc.collection.objects.link(cap)
        cap.location = Vector(cap_at) + Vector((0, 0, 1.215)); cap.scale = (1, 1, 1)
    elif cap.name in sc.collection.objects: sc.collection.objects.unlink(cap)
    d = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
    cam.location = Vector(target) + d * dist; cam.data.lens = lens
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    p = bpy.app.tempdir + f"ld_{len(tiles)}.png"; sc.render.filepath = p; bpy.ops.render.render(write_still=True, scene=sc.name)
    im = bpy.data.images.load(p); a = np.array(im.pixels[:], np.float32).reshape(480, 640, 4); bpy.data.images.remove(im); tiles.append(a)
def vis(names):
    for o in sc.collection.objects:
        if o.type == "MESH" and o != cap: o.hide_render = o.name not in names
vis({"SM_AbilityShrine"}); bpy.data.objects["SM_AbilityShrine"].location = (0, 0, 0)
shot((0, 0, 1.0), 4.2, 0, 0.05); shot((0, 0, 1.0), 4.2, math.radians(90), 0.05); shot((0, 0, 1.0), 4.2, math.radians(-40), 0.35)
shot((0, 0, 1.1), 12.0, math.radians(-25), 0.12, cap_at=(1.6, 0.0, 0))
vis({"Dais", "Stones"})
shot((0, 0, 0.3), 13, 0, 0.12); shot((0, 0, 0.3), 13, math.radians(90), 0.12); shot((0, 0, 0.3), 11, math.radians(-40), 0.6)
shot((0, 0, 0.6), 12.0, math.radians(20), 0.25, cap_at=(0.0, -1.2, 0))
rows = [np.concatenate(tiles[i:i + 4], 1) for i in (0, 4)]
sheet = np.concatenate(rows[::-1], 0)
img = bpy.data.images.new("sheet", sheet.shape[1], sheet.shape[0]); img.pixels.foreach_set(sheet.ravel())
img.filepath_raw = out; img.file_format = "PNG"; img.save()
print("SHEET", out)
