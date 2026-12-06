# Review renders: ortho views of the given collections in a temporary scene (user scene untouched).
import bpy, math, os
from mathutils import Vector
VIEWS = {"Front": 0, "FrontRight": 45, "Right": 90, "BackRight": 135, "Back": 180, "BackLeft": 225, "Left": 270, "FrontLeft": 315}
def set_pose(arm_deg=0.0, leg_deg=0.0, armature="Female"):
    """Comparison pose only (reference A-pose: arms lower, feet apart). 0, 0 restores the rest pose."""
    from mathutils import Matrix
    a = bpy.data.objects[armature]
    for pb in a.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    for nme, ang in (("CC_Base_L_Upperarm", arm_deg), ("CC_Base_R_Upperarm", -arm_deg), ("CC_Base_L_Thigh", -leg_deg), ("CC_Base_R_Thigh", leg_deg)):
        if not ang: continue
        pb = a.pose.bones[nme]; piv = pb.bone.head_local.copy()
        R = Matrix.Translation(piv) @ Matrix.Rotation(math.radians(ang), 4, 'Y') @ Matrix.Translation(-piv)
        pb.matrix = R @ pb.matrix; bpy.context.view_layer.update()
    for nme, ang in (("CC_Base_L_Foot", leg_deg), ("CC_Base_R_Foot", -leg_deg)):
        if not ang: continue
        pb = a.pose.bones[nme]; piv = pb.matrix.to_translation()
        R = Matrix.Translation(piv) @ Matrix.Rotation(math.radians(ang), 4, 'Y') @ Matrix.Translation(-piv)
        pb.matrix = R @ pb.matrix; bpy.context.view_layer.update()

def render(out_dir, collections=("LOW", "HAIR_SRC"), res=640, views=None, face=True, zmin=-0.01, zmax=1.80, engine=None, prefix="M_"):
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.data.scenes.new("CS2_ReviewTmp")
    for c in collections:
        if c in bpy.data.collections: sc.collection.children.link(bpy.data.collections[c])
    try: sc.render.engine = engine or 'BLENDER_EEVEE_NEXT'
    except TypeError: pass
    w = bpy.data.worlds.new("CS2_W"); sc.world = w; w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND'); bg.inputs[0].default_value = (0.9, 0.9, 0.9, 1); bg.inputs[1].default_value = 0.55
    sun = bpy.data.objects.new("CS2_S", bpy.data.lights.new("CS2_S", "SUN")); sun.data.energy = 2.4; sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("CS2_C", bpy.data.cameras.new("CS2_C")); cam.data.type = 'ORTHO'; sc.collection.objects.link(cam); sc.camera = cam
    sc.render.resolution_x = sc.render.resolution_y = res; sc.render.film_transparent = True; sc.view_settings.view_transform = 'Standard'
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
    outs = []; h = zmax - zmin
    def shot(name, ang, ctr, scale, elev=0.0):
        r = math.radians(ang); e = math.radians(elev)
        d = Vector((-math.sin(r)*math.cos(e), -math.cos(r)*math.cos(e), math.sin(e)))   # "Right" looks at the character's right side (-X)
        cam.location = Vector(ctr) + d*5; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.ortho_scale = scale
        ld = Vector((-math.sin(r - 0.5), -math.cos(r - 0.5), 1.1)); sun.rotation_euler = ld.to_track_quat('Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(out_dir, prefix + name + ".png"); bpy.ops.render.render(write_still=True, scene=sc.name); outs.append(sc.render.filepath)
    for n, a in VIEWS.items():
        if views is not None and n not in views: continue
        shot(n, a, (0, 0, (zmin + zmax)/2), h*1.04)
    if face:
        for n, a in (("Face", 0), ("HeadRight", 90), ("HeadBack", 180), ("HeadLeft", 270)):
            if views is not None and n not in views: continue
            shot(n, a, (0, 0.01, 1.63), 0.46)
    bpy.data.scenes.remove(sc); bpy.data.objects.remove(sun); bpy.data.objects.remove(cam); bpy.data.worlds.remove(w)
    return outs
