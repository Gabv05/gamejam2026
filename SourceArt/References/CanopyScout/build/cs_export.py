# Headless export stage: join LOW parts -> one skinned mesh, atlas UVs, bake to one 2K set, FBX to Unity, save .blend.
# blender -b SourceArt/Blender/CanopyScout.blend --factory-startup --python-exit-code 1 -P cs_export.py -- [--nobake]
import bpy, bmesh, math, os, sys, time, json
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.append(HERE)
import cs_core as C, cs_render
ROOT = os.path.abspath(os.path.join(HERE, "../../../.."))
OUT_M = os.path.join(ROOT, "Assets/_Game/Art/Models/CanopyScout"); OUT_T = os.path.join(ROOT, "SourceArt/Textures/CanopyScout/bake")
SIZE = 2048; NAME = "CanopyScout_LOD0"
args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
t0 = time.time(); R = {}
def log(*a): print("[cs_export %.0fs]" % (time.time()-t0), *a); sys.stdout.flush()

sc = bpy.context.scene; vl = bpy.context.view_layer
exp = C.coll("EXPORT")
for o in list(exp.objects): C.kill(o.name)
dg = bpy.context.evaluated_depsgraph_get(); parts = []
for o in sorted(bpy.data.collections["LOW"].objects, key=lambda o: o.name):
    if o.type != 'MESH': continue
    for m in o.modifiers:
        if m.type == 'ARMATURE': m.show_viewport = False
    dg.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    for m in o.modifiers:
        if m.type == 'ARMATURE': m.show_viewport = True
    c = o.copy(); c.data = me; c.modifiers.clear(); c.name = "X_" + o.name; exp.objects.link(c)
    for cc in c.users_collection:
        if cc != exp: cc.objects.unlink(c)
    parts.append(c)
R["parts"] = len(parts)
for o in bpy.context.selected_objects: o.select_set(False)
for c in parts: c.select_set(True)
vl.objects.active = next(p for p in parts if p.name == "X_CS_Body")
bpy.ops.object.join()
ob = vl.objects.active; ob.name = NAME; ob.data.name = NAME; me = ob.data
ob.parent = C.arm(); md = ob.modifiers.new("Armature", 'ARMATURE'); md.object = C.arm()
# triangulate + normals
bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth = True
me.set_sharp_from_angle(angle=math.radians(62))
# weights: max 4 influences, normalised
gi = {g.index: g for g in ob.vertex_groups}; over = 0
for v in me.vertices:
    gs = sorted(((g.weight, g.group) for g in v.groups), reverse=True)
    if len(gs) > 4:
        over += 1
        for w, g in gs[4:]: gi[g].remove([v.index])
        gs = gs[:4]
    tot = sum(w for w, g in gs)
    if tot <= 0: gi[ob.vertex_groups["CC_Base_Hip"].index if "CC_Base_Hip" in ob.vertex_groups else 0].add([v.index], 1.0, 'REPLACE'); continue
    for w, g in gs: gi[g].add([v.index], w/tot, 'REPLACE')
R["verts_over4_trimmed"] = over
for g in list(ob.vertex_groups):
    if g.name not in C.arm().data.bones: ob.vertex_groups.remove(g)
log("joined", len(me.polygons), "tris", len(me.vertices), "verts")

# ---- atlas UVs
if "Channel0" not in me.uv_layers: raise SystemExit("Channel0 missing")
uvm = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
n = len(me.loops); buf = np.empty(n*2, np.float32); me.uv_layers["Channel0"].data.foreach_get("uv", buf); me.uv_layers["UVMap"].data.foreach_set("uv", buf)
me.uv_layers.active = me.uv_layers["UVMap"]; me.uv_layers["UVMap"].active_render = True
keep = {i for i, m in enumerate(me.materials) if m.name in ("CS_SkinHead", "CS_skin", "CS_nail", "CS_Eye")}
headi = {i for i, m in enumerate(me.materials) if m.name in ("CS_SkinHead",)}
for p in me.polygons: p.select = p.material_index not in keep
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='FACE')
bpy.ops.uv.smart_project(angle_limit=math.radians(70), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.average_islands_scale()
bpy.ops.object.mode_set(mode='OBJECT')
# focal areas: head x1.7, eyes x2.5 (scaled about a common pivot; pack separates the islands again)
uv = np.empty(n*2, np.float32); uvm = me.uv_layers["UVMap"]; uvm.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
eyei = {i for i, m in enumerate(me.materials) if m.name == "CS_Eye"}
for p in me.polygons:
    s = 2.3 if p.material_index in headi else (2.5 if p.material_index in eyei else 1.0)
    if s != 1.0:
        li = list(p.loop_indices); uv[li] = uv[li]*s
uvm.data.foreach_set("uv", uv.ravel())
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
try: bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=0.0016, shape_method='CONCAVE')
except Exception as e:
    log("concave pack failed", e); bpy.ops.uv.pack_islands(rotate=True, margin=0.002)
bpy.ops.object.mode_set(mode='OBJECT')
uvm.data.foreach_get("uv", uv.ravel()); uv = np.empty(n*2, np.float32); uvm.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
area = 0.0
for p in me.polygons:
    a, b, c = (uv[i] for i in p.loop_indices); area += abs((b[0]-a[0])*(c[1]-a[1]) - (c[0]-a[0])*(b[1]-a[1]))/2
R["uv_coverage_sum"] = round(float(area), 4); R["uv_min"] = uv.min(0).round(4).tolist(); R["uv_max"] = uv.max(0).round(4).tolist()
log("uv packed, coverage", R["uv_coverage_sum"])

def new_img(name, alpha=False, cs='sRGB'):
    old = bpy.data.images.get(name)
    if old: bpy.data.images.remove(old)
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=alpha, float_buffer=False); im.colorspace_settings.name = cs; return im
def px(im): a = np.empty(SIZE*SIZE*4, np.float32); im.pixels.foreach_get(a); return a.reshape(SIZE, SIZE, 4)
def save(im, path, mode='RGB'):
    s2 = bpy.context.scene.render.image_settings; im.filepath_raw = path; im.file_format = 'PNG'
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = mode; sc.render.image_settings.color_depth = '8'; sc.render.image_settings.compression = 60
    im.save_render(path, scene=sc) if False else im.save()

if "--nobake" not in args:
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 1; sc.render.bake.margin = 10; sc.render.bake.use_clear = True
    sc.render.bake.use_selected_to_active = False
    for o in bpy.context.selected_objects: o.select_set(False)
    ob.select_set(True); vl.objects.active = ob
    # hide everything else from the bake rays (AO)
    hr = {o.name: o.hide_render for o in sc.objects}
    for o in sc.objects:
        if o != ob: o.hide_render = True
    def target(im):
        for m in me.materials:
            nt = m.node_tree; nd = nt.nodes.get("CS_BAKE") or nt.nodes.new("ShaderNodeTexImage"); nd.name = "CS_BAKE"; nd.image = im
            for x in nt.nodes: x.select = False
            nd.select = True; nt.nodes.active = nd
    bc = new_img("T_CanopyScout_BaseColor"); target(bc); bpy.ops.object.bake(type='DIFFUSE', pass_filter={'COLOR'}); log("basecolor baked")
    ro = new_img("T_CanopyScout_Roughness", cs='Non-Color'); target(ro); bpy.ops.object.bake(type='ROUGHNESS'); log("roughness baked")
    saved = []
    for m in me.materials:
        b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED"); mv = b.inputs["Metallic"].default_value
        saved.append((b, tuple(b.inputs["Emission Color"].default_value), b.inputs["Emission Strength"].default_value))
        b.inputs["Emission Color"].default_value = (mv, mv, mv, 1); b.inputs["Emission Strength"].default_value = 1.0
    mt = new_img("T_CanopyScout_Metallic", cs='Non-Color'); target(mt); bpy.ops.object.bake(type='EMIT'); log("metallic baked")
    for b, c, s in saved: b.inputs["Emission Color"].default_value = c; b.inputs["Emission Strength"].default_value = s
    sc.cycles.samples = 48
    ao = new_img("T_CanopyScout_AO", cs='Non-Color'); target(ao); bpy.ops.object.bake(type='AO'); log("ao baked")
    for m in me.materials:
        nd = m.node_tree.nodes.get("CS_BAKE")
        if nd: m.node_tree.nodes.remove(nd)
    A = px(ao); A[..., :3] = 0.68 + 0.32*np.clip(A[..., :3], 0, 1)**0.7; A[..., 3] = 1; ao.pixels.foreach_set(A.ravel())
    Rg = px(ro); Mt = px(mt); ms = new_img("T_CanopyScout_MetallicSmoothness", alpha=True, cs='Non-Color'); ms.alpha_mode = 'STRAIGHT'
    P = np.zeros((SIZE, SIZE, 4), np.float32); P[..., 0] = P[..., 1] = P[..., 2] = Mt[..., 0]; P[..., 3] = np.clip(1.0 - Rg[..., 0], 0, 1)*0.55; ms.pixels.foreach_set(P.ravel())
    os.makedirs(OUT_T, exist_ok=True)
    for im, nm in ((bc, "BaseColor"), (ao, "AO"), (ms, "MetallicSmoothness")):
        for d in (OUT_M, OUT_T):
            im.filepath_raw = os.path.join(d, "T_CanopyScout_%s.png" % nm); im.file_format = 'PNG'; im.save()
    for im in (ro, mt): bpy.data.images.remove(im)
    for im, nm in ((bc, "BaseColor"), (ao, "AO"), (ms, "MetallicSmoothness")):
        im.filepath = "//../Textures/CanopyScout/bake/T_CanopyScout_%s.png" % nm
    for o in sc.objects: o.hide_render = hr.get(o.name, False)

# ---- single runtime material
mat = bpy.data.materials.get("M_CanopyScout") or bpy.data.materials.new("M_CanopyScout"); mat.use_nodes = True; nt = mat.node_tree
for x in list(nt.nodes):
    if x.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL"): nt.nodes.remove(x)
b = next(x for x in nt.nodes if x.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = 0.8
def tex(nm, cs):
    im = bpy.data.images.get("T_CanopyScout_" + nm) or bpy.data.images.load(os.path.join(OUT_T, "T_CanopyScout_%s.png" % nm)); im.colorspace_settings.name = cs
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = im; return t
tb = tex("BaseColor", "sRGB"); ta = tex("AO", "Non-Color"); mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0
nt.links.new(tb.outputs[0], mix.inputs[6]); nt.links.new(ta.outputs[0], mix.inputs[7]); nt.links.new(mix.outputs[2], b.inputs["Base Color"])
me.materials.clear(); me.materials.append(mat)
for p in me.polygons: p.material_index = 0
me.uv_layers.remove(me.uv_layers["Channel0"])
mat.use_backface_culling = False

# ---- stats + FBX
R.update(tris=len(me.polygons), verts=len(me.vertices), materials=len(me.materials), bones=len(C.arm().data.bones),
         used_groups=len({g.group for v in me.vertices for g in v.groups}), uv_layers=[u.name for u in me.uv_layers])
co = np.array([v.co[:] for v in me.vertices]); R["bounds_min"] = co.min(0).round(4).tolist(); R["bounds_max"] = co.max(0).round(4).tolist()
for o in bpy.context.selected_objects: o.select_set(False)
a = C.arm()
for cc in a.users_collection: cc.hide_viewport = False
a.hide_set(False); a.hide_viewport = False; a.select_set(True); ob.select_set(True); vl.objects.active = a
fbx = os.path.join(OUT_M, "CanopyScout.fbx")
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False,
                         bake_anim=False, mesh_smooth_type='OFF', use_armature_deform_only=False, use_mesh_modifiers=False, path_mode='AUTO')
R["fbx_bytes"] = os.path.getsize(fbx); log("fbx written")
out = [a2 for a2 in args if a2.startswith("--render=")]
if out: cs_render.render(out[0].split("=", 1)[1], collection="EXPORT")
bpy.ops.wm.save_mainfile()
R["collections"] = {c.name: [o.name for o in c.objects] for c in bpy.data.collections if c.name in ("HIGH", "LOW", "EXPORT", "CC_BODY")}
print("RESULT " + json.dumps(R))
