# Headless rebuild of every LOW part from the unchanged CC4 base, then save.
# blender -b SourceArt/Blender/CanopyScout.blend --factory-startup --python-exit-code 1 -P cs_build_all.py
import bpy, os, sys, json
sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import cs_parts
for n in ("Body", "Eye"):
    o = bpy.data.objects[n]; o.hide_viewport = True; o.hide_render = True
r = cs_parts.build_all()
bpy.ops.wm.save_mainfile()
print("BUILD " + json.dumps({k: (v if isinstance(v, int) else str(v)) for k, v in r.items()}))
