# JAM-019: export each CanopyScout_* action as its own FBX (armature only, 142 bones), same axis/scale settings as CanopyScoutV2.fbx.
import bpy, os, sys, json
ROOT = "/Users/lewis/Documents/GameJam2026"; OUT = os.path.join(ROOT, "Assets/_Game/Art/Animations/CanopyScout")
names = [a for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []
names = names or ["Idle", "Walk", "WalkSlow", "Run", "Roll"]
arm = bpy.data.objects["Female"]; sc = bpy.context.scene; vl = bpy.context.view_layer
for o in bpy.data.objects: o.select_set(False)
arm.hide_set(False); arm.select_set(True); vl.objects.active = arm
R = {}
for nm in names:
    act = bpy.data.actions["CanopyScout_" + nm]; arm.animation_data.action = act
    n = int(act["jam019_frames"]); sc.frame_start, sc.frame_end = 0, n
    fp = os.path.join(OUT, "CanopyScout_%s.fbx" % nm)
    sc.name = nm   # FBX take name = scene name; matches the Adventurer takes ("Idle", "Roll", ...)
    bpy.ops.export_scene.fbx(filepath=fp, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False,
                             use_armature_deform_only=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                             bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
    R[nm] = {"path": fp, "bytes": os.path.getsize(fp), "frames": n}
sc.name = "Scene"; arm.animation_data.action = bpy.data.actions["CanopyScout_Idle"]; sc.frame_start, sc.frame_end = 0, 90
bpy.ops.wm.save_mainfile()
print("RESULT " + json.dumps(R))
