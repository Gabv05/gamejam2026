# JAM-073: kit review sheets in the contact-sheet layout (label | front | side | 3/4 | top), BK material approximation.
# blender -b SourceArt/Blender/TutorialRocks.blend --factory-startup --python-exit-code 1 -P tr_review.py -- <out_dir> [names,comma]
import bpy, sys, os, json, importlib
sys.path.insert(0, os.path.dirname(__file__))
import tr_common as C; importlib.reload(C)
args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]; os.makedirs(OUT + "/_cells", exist_ok=True)
stats = json.load(open("/Users/lewis/Documents/GameJam2026/SourceArt/References/TutorialRocks/tr_stats.json"))
C.setup_render(int(args[2]) if len(args) > 2 else 320)
import math
bpy.data.objects["TR_Sun"].rotation_euler = (math.radians(50), 0, math.radians(145))  # light the kit face (Unity -Z = Blender +Y)
groups = {"kit_sheet_cliffs": [n for n in stats if n.startswith("TR_Cliff")], "kit_sheet_props": [n for n in stats if not n.startswith("TR_Cliff")]}
if len(args) > 1 and args[1]:
    groups = {"kit_sheet_sel": args[1].split(",")}
for sheet, names in groups.items():
    rows = []
    for n in names:
        o = bpy.data.objects[n]; s = stats[n]
        sz = [round(b - a, 2) for a, b in zip(s["unity_min"], s["unity_max"])]
        cells = [C.label_cell([n.replace("TR_", ""), f"{sz[0]} x {sz[2]} x {sz[1]} m", "(W x D x H, Unity)", f"{s['tris']} tris", "mat " + s["material"],
                               "cols: front side 3/4 top"], f"{OUT}/_cells/{n}_label.png")]
        # front = Unity -Z side = Blender +Y side
        cells += C.render_views([o], f"{OUT}/_cells/{n}", views=("front_u", "side", "threequarter_u", "top"))
        rows.append(cells)
    C.tile(rows, f"{OUT}/{sheet}.png")
    print("RESULT", f"{OUT}/{sheet}.png")
