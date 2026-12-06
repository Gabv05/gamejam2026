# JAM-019: create SourceArt/Blender/CanopyScoutAnim.blend from the Player's model FBX (CanopyScoutV2.fbx), new file only.
import bpy, os, json
ROOT = "/Users/lewis/Documents/GameJam2026"
OUT = os.path.join(ROOT, "SourceArt/Blender/CanopyScoutAnim.blend")
assert not os.path.exists(OUT), "refusing to overwrite"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(ROOT, "Assets/_Game/Art/Models/CanopyScoutV2/CanopyScoutV2.fbx"), automatic_bone_orientation=False)
sc = bpy.context.scene; sc.render.fps = 30; sc.render.fps_base = 1.0; sc.frame_start = 0; sc.frame_end = 24
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in meshes: o.name = "CSA_ScoutMesh"
arm.name = "Female"  # keep the FBX node name so clip paths match the model
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
arm.animation_data_clear()
for pb in arm.pose.bones: pb.rotation_mode = 'QUATERNION'
txt = bpy.data.texts.new("README_JAM019")
txt.write("JAM-019 Canopy Scout clips. Rig imported from Assets/_Game/Art/Models/CanopyScoutV2/CanopyScoutV2.fbx (Player model).\n"
          "Authoring: SourceArt/References/CanopyScoutAnim/build/csa_author.py; export: csa_export.py. Forward = -Y, up = +Z.\n")
bpy.ops.wm.save_as_mainfile(filepath=OUT)
print("RESULT", json.dumps({"arm": arm.name, "bones": len(arm.data.bones), "meshes": [(o.name, len(o.data.vertices), [m.type for m in o.modifiers]) for o in meshes],
      "arm_mw": [list(r) for r in arm.matrix_world]}))
