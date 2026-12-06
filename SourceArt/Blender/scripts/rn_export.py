# JAM-084: export the rune props with the house FBX settings (axis_forward -Z, axis_up Y, bake_space_transform).
import bpy
D = "/Users/lewis/Documents/GameJam2026/Assets/_Game/Art/Models/Runes/"
import os; os.makedirs(D, exist_ok=True)
for fname, names in (("SM_AbilityShrine.fbx", ["SM_AbilityShrine"]), ("SM_GolemSummonCircle.fbx", ["Dais", "Stones", "Dais_Col"])):
    bpy.ops.object.select_all(action="DESELECT")
    for n in names:
        o = bpy.data.objects[n]; o.hide_set(False); o.hide_viewport = False; o.select_set(True)
    bpy.context.view_layer.objects.active = bpy.data.objects[names[0]]
    bpy.ops.export_scene.fbx(filepath=D + fname, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, object_types={"MESH"}, use_mesh_modifiers=True,
        mesh_smooth_type="FACE", use_tspace=True, add_leaf_bones=False, path_mode="STRIP", embed_textures=False)
    print("EXPORTED", D + fname)
