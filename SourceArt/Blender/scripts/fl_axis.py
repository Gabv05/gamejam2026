# JAM-079: 1 m cube + markers at Unity +X (Blender -X) and Unity +Z (Blender -Y), exported with the TR_FallenLog settings.
import bpy
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0.5)); c = bpy.context.active_object; c.name = "Cube1m"
bpy.ops.mesh.primitive_cube_add(size=0.2, location=(-1.0, 0, 0.5)); bpy.context.active_object.name = "MarkUnityPosX"
bpy.ops.mesh.primitive_cube_add(size=0.2, location=(0, -1.0, 0.5)); bpy.context.active_object.name = "MarkUnityPosZ"
for o in bpy.data.objects: o.select_set(True)
bpy.ops.export_scene.fbx(filepath="/Users/lewis/Documents/GameJam2026/Assets/_Game/Art/Models/TutorialRocks/TR_AxisScaleTest_Log.fbx", use_selection=True, apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH"}, use_mesh_modifiers=True,
    mesh_smooth_type="FACE", use_tspace=True, colors_type="LINEAR", add_leaf_bones=False, path_mode="STRIP", embed_textures=False)
print("RESULT axis test exported")
