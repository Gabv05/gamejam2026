# JAM-073: inspect BK PureNature jungle rock/cliff FBXs (headless, read-only on the FBX files)
import bpy, bmesh, os, json, math
ROOT = "/Users/lewis/Documents/GameJam2026/Assets/BK/PureNature_Jungle/Models"
import sys
OBJ = sys.argv[sys.argv.index("--")+1] if "--" in sys.argv else ""
files = [f"{ROOT}/Cliff/JungleCliff_{i}.fbx" for i in range(5)] + [f"{OBJ}/JungleBoulder_{i}.obj" for i in range(4)] + [f"{ROOT}/Rocks/Block_{i}.fbx" for i in (1,2,3)]
bpy.ops.wm.read_factory_settings(use_empty=True)
out = {}
for f in files:
    before = set(bpy.data.objects)
    if f.endswith(".obj"): bpy.ops.wm.obj_import(filepath=f, forward_axis="NEGATIVE_Z", up_axis="Y")
    else: bpy.ops.import_scene.fbx(filepath=f)
    new = [o for o in bpy.data.objects if o not in before and o.type == 'MESH']
    for o in new:
        dg = bpy.context.evaluated_depsgraph_get()
        me = o.data
        bm = bmesh.new(); bm.from_mesh(me); bm.transform(o.matrix_world)
        tris = sum(len(f.verts) - 2 for f in bm.faces)
        xs = [v.co for v in bm.verts]
        mn = [min(c[i] for c in xs) for i in range(3)]; mx = [max(c[i] for c in xs) for i in range(3)]
        uvl = bm.loops.layers.uv
        uvinfo = {}
        for layer in uvl.keys():
            l = uvl[layer]
            us = [lp[l].uv for fa in bm.faces for lp in fa.loops]
            uarea = 0.0; warea = 0.0
            for fa in bm.faces:
                warea += fa.calc_area()
                pts = [lp[l].uv for lp in fa.loops]
                a = 0.0
                for i in range(1, len(pts) - 1):
                    a += abs((pts[i] - pts[0]).cross(pts[i + 1] - pts[0])) / 2
                uarea += a
            uvinfo[layer] = dict(u=[round(min(p.x for p in us), 3), round(max(p.x for p in us), 3)], v=[round(min(p.y for p in us), 3), round(max(p.y for p in us), 3)],
                                 uv_per_m=round(math.sqrt(uarea / max(warea, 1e-9)), 4))
        # normal.z distribution (fraction of area facing up > 0.5)
        up = sum(fa.calc_area() for fa in bm.faces if fa.normal.z > 0.5); tot = sum(fa.calc_area() for fa in bm.faces)
        out[os.path.basename(f) + ":" + o.name] = dict(tris=tris, size=[round(mx[i] - mn[i], 2) for i in range(3)], min=[round(v, 2) for v in mn],
            scale=[round(s, 3) for s in o.scale], rot=[round(math.degrees(r), 1) for r in o.rotation_euler], mats=[m.name for m in me.materials if m], uv=uvinfo,
            up_frac=round(up / tot, 3), vcols=[c.name for c in me.color_attributes])
        bm.free()
print("RESULT " + json.dumps(out))
