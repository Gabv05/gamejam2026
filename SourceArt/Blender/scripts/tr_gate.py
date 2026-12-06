# JAM-073 delivery gate: bx_audit.deliverable (game) per piece + UV bounds + bx_review sheet for representative pieces.
import bpy, sys, os, json
sys.path.insert(0, "/private/tmp/claude-501/s/306865719138/scratchpad/bxpatch"); sys.path.append("/Users/lewis/Documents/GameJam2026/.claude/skills/scenario-blender-expert/scripts")
import bx_audit, bx_review
OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT, exist_ok=True)
res = {}
for o in [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("TR_")]:
    d = bx_audit.deliverable([o], profile="game")
    uv = o.data.uv_layers[0].data
    us = [l.uv.x for l in uv]; vs = [l.uv.y for l in uv]
    res[o.name] = dict(passed=d["pass"], errors=d["errors"], warnings=d["warnings"], uv_u=[round(min(us), 3), round(max(us), 3)], uv_v=[round(min(vs), 3), round(max(vs), 3)])
    print("GATE", o.name, json.dumps(res[o.name]))
json.dump(res, open(OUT + "/gate.json", "w"), indent=1)
sel = [bpy.data.objects[n] for n in ("TR_CliffLedge_Straight_A",)]
bx_review.review(sel, OUT + "/review_straight", views=("front", "right", "threequarter", "back"), modes=("silhouette", "matcap", "wire"), res=400)
bx_review.review([bpy.data.objects["TR_CliffLedge_OutsideCorner"]], OUT + "/review_outside", views=("front", "right", "threequarter", "back"), modes=("matcap", "wire"), res=400)
print("RESULT done")
