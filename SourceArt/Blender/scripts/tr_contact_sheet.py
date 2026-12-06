# JAM-073: multi-view contact sheet of BK PureNature jungle rocks/cliffs (reference for the tutorial rock kit).
# blender -b --factory-startup --python-exit-code 1 -P tr_contact_sheet.py -- <bk_obj_dir> <out_png>
import bpy, sys, os, importlib
sys.path.insert(0, os.path.dirname(__file__))
import tr_common as C; importlib.reload(C)
args = sys.argv[sys.argv.index("--") + 1:]
OBJ, OUT = args[0], args[1]
TMP = os.path.join(os.path.dirname(OUT), "_cells"); os.makedirs(TMP, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
C.setup_render(384)
ITEMS = [  # (label, file, object name filter, BK material key)
    ("JungleCliff_0", C.BK + "/Models/Cliff/JungleCliff_0.fbx", "LOD0", "JungleCliff"),
    ("JungleCliff_2", C.BK + "/Models/Cliff/JungleCliff_2.fbx", "LOD0", "JungleCliff 2"),
    ("JungleCliff_4", C.BK + "/Models/Cliff/JungleCliff_4.fbx", "LOD0", "JungleCliff 4"),
    ("JungleBoulder_1", OBJ + "/JungleBoulder_1.obj", "", "JungleBoulder_1"),
    ("JungleBoulder_3", OBJ + "/JungleBoulder_3.obj", "", "JungleBoulder_3"),
    ("Block_2", C.BK + "/Models/Rocks/Block_2.fbx", "LOD0", "Block_2"),
]
rows = []
for label, f, filt, key in ITEMS:
    before = set(bpy.data.objects)
    if f.endswith(".obj"): bpy.ops.wm.obj_import(filepath=f, forward_axis="NEGATIVE_Z", up_axis="Y")
    else: bpy.ops.import_scene.fbx(filepath=f)
    new = [o for o in bpy.data.objects if o not in before]
    keep = [o for o in new if o.type == "MESH" and filt in o.name]
    for o in new:
        if o not in keep: bpy.data.objects.remove(o)
    o = keep[0]
    o.data.materials.clear(); o.data.materials.append(C.bk_material("REF_" + key, key))
    for p in o.data.polygons: p.use_smooth = True
    mn, mx, _ = C.world_bbox([o])
    # sit on the ground, centred
    bpy.context.view_layer.update()
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    cells = [C.label_cell([label, "BK PureNature Jungle", f"{mx.x-mn.x:.2f} x {mx.y-mn.y:.2f} x {mx.z-mn.z:.2f} m", "(W x D x H)", f"{tris} tris", "mat " + key,
                           "cols: front side 3/4 top"], os.path.join(TMP, label + "_label.png"))]
    cells += C.render_views([o], os.path.join(TMP, label))
    rows.append(cells)
    o.hide_render = True
C.tile(rows, OUT)
print("RESULT", OUT)
