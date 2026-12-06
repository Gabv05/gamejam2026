# JAM-084 review sheets: blender -b Runes.blend --factory-startup --python-exit-code 1 -P rn_review.py -- <out_dir> <obj,obj> [modes] [culling]
import sys; sys.path.append("/Users/lewis/Documents/GameJam2026/SourceArt/Blender/scripts")
import rn_compat, bpy
a = sys.argv[sys.argv.index("--") + 1:]
objs = [bpy.data.objects[n] for n in a[1].split(",")]
kw = {}
if len(a) > 2 and a[2]: kw["modes"] = a[2].split(",")
if len(a) > 3: kw["culling"] = a[3] == "1"
print("SHEET", rn_compat.bx_review.review(objs, a[0], res=400, **kw))
