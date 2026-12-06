# JAM-084 delivery gate: bx_audit.deliverable(profile="game") per asset (Dais_Col is collision only, gated separately).
import sys, json; sys.path.append("/Users/lewis/Documents/GameJam2026/SourceArt/Blender/scripts")
import rn_compat, bpy
A = rn_compat.bx_audit
out = {}
for key, names in (("shrine", ["SM_AbilityShrine"]), ("circle", ["Dais", "Stones"]), ("collider", ["Dais_Col"])):
    r = A.deliverable([bpy.data.objects[n] for n in names], profile="game")
    out[key] = {"pass": r["pass"], "errors": r["errors"], "warnings": r["warnings"]}
json.dump(out, open("/Users/lewis/Documents/GameJam2026/SourceArt/References/Runes/bx_audit_gate.json", "w"), indent=1)
print("RESULT " + json.dumps(out))
