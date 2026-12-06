# Review renders: 8 ortho views + face close-up of the LOW (or EXPORT) collection, transparent film, temp scene.
import bpy, math, os
from mathutils import Vector
VIEWS = {"Front": 0, "FrontRight": 45, "Right": 90, "BackRight": 135, "Back": 180, "BackLeft": 225, "Left": 270, "FrontLeft": 315}
def render(out_dir, collection="LOW", res=600, views=None, face=True, engine=None, height=1.868):
    os.makedirs(out_dir, exist_ok=True)
    cur = bpy.context.window.scene if bpy.context.window else bpy.context.scene
    sc = bpy.data.scenes.new("CS_ReviewTmp"); sc.collection.children.link(bpy.data.collections[collection])
    try: sc.render.engine = engine or 'BLENDER_EEVEE_NEXT'
    except TypeError: pass
    w = bpy.data.worlds.new("CS_W"); sc.world = w; w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND'); bg.inputs[0].default_value = (0.9, 0.9, 0.9, 1); bg.inputs[1].default_value = 0.55
    sun = bpy.data.objects.new("CS_S", bpy.data.lights.new("CS_S", "SUN")); sun.data.energy = 2.4; sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("CS_C", bpy.data.cameras.new("CS_C")); cam.data.type = 'ORTHO'; sc.collection.objects.link(cam); sc.camera = cam
    sc.render.resolution_x = sc.render.resolution_y = res; sc.render.film_transparent = True; sc.view_settings.view_transform = 'Standard'
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
    outs = []
    def shot(name, ang, ctr, scale, elev=0.0):
        r = math.radians(ang); e = math.radians(elev)
        # the character faces -Y; view "Right" looks at the character's right side (its -X), as on the contact sheet
        d = Vector((-math.sin(r)*math.cos(e), -math.cos(r)*math.cos(e), math.sin(e)))
        cam.location = Vector(ctr) + d*5; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.ortho_scale = scale
        ld = Vector((-math.sin(r - 0.5), -math.cos(r - 0.5), 1.1)); sun.rotation_euler = ld.to_track_quat('Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(out_dir, "M_" + name + ".png"); bpy.ops.render.render(write_still=True, scene=sc.name); outs.append(sc.render.filepath)
    for n, a in VIEWS.items():
        if views and n not in views: continue
        shot(n, a, (0, 0, height/2), height*1.3)
    if face:
        shot("Face", 0, (0, 0, 1.62), 0.50)
        if not views: shot("HeadBack", 180, (0, 0, 1.62), 0.50); shot("HeadRight", 90, (0, 0, 1.62), 0.50); shot("HeadLeft", 270, (0, 0, 1.62), 0.50)
    bpy.data.scenes.remove(sc); bpy.data.objects.remove(sun); bpy.data.objects.remove(cam); bpy.data.worlds.remove(w)
    return outs
