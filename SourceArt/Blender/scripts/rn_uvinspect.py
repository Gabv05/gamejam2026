# JAM-084: UV layout images + uv_qa for the rune props (reads Runes.blend, writes review PNGs).
import bpy, sys, json, numpy as np
SK = "/Users/lewis/Documents/GameJam2026/.claude/skills"
sys.path.append(SK + "/scenario-blender-uv-baking/scripts"); import bx_uvbake as ub
OUT = "/Users/lewis/Documents/GameJam2026/SourceArt/References/Runes/"
res = {}
for name, tr in (("SM_AbilityShrine", 1024), ("Dais", 2048), ("Stones", 2048)):
    o = bpy.data.objects[name]
    ub.uv_layout_image(o, OUT + f"uv_{name}.png", res=1024)
    q = ub.uv_qa(o, tr)
    res[name] = {"verdict": ub.uv_verdict(q, "game"), "td": ub.texel_density(o, tr)["px_per_m"],
                 **{k: q[k] for k in ("islands", "flipped_faces", "overlap_px_pct", "min_gap_px") if k in q},
                 "top_islands": sorted([(round(i.get("uv_w", 0), 3), round(i.get("uv_h", 0), 3)) for i in q.get("island_list", [])], reverse=True)[:5] if q.get("island_list") else None}
    if name == "Dais":
        print("QAKEYS", list(q.keys()))
print("RESULT " + json.dumps(res, default=str))
