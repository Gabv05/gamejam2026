# Headless export stage for Canopy Scout V2: LOW parts -> one skinned mesh, atlas UVs, high-to-low bake, FBX + textures.
# blender -b SourceArt/Blender/CanopyScoutV2.blend --factory-startup --python-exit-code 1 -P cs2_export.py -- [--nobake] [--size=2048]
import bpy, bmesh, math, os, sys, time, json
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.append(HERE)
ROOT = os.path.abspath(os.path.join(HERE, "../../../.."))
sys.path.append(os.path.join(ROOT, ".claude/skills/scenario-blender-uv-baking/scripts")); sys.path.append(os.path.join(ROOT, ".claude/skills/scenario-blender-expert/scripts"))
import cs2_core as C, cs2_render
OUT_M = os.path.join(ROOT, "Assets/_Game/Art/Models/CanopyScoutV2"); OUT_T = os.path.join(ROOT, "SourceArt/Textures/CanopyScoutV2/bake")
REV = os.path.join(ROOT, "SourceArt/References/CanopyScoutV2/stage")
args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
SIZE = int(next((a.split("=")[1] for a in args if a.startswith("--size=")), 2048)); NAME = "CanopyScoutV2_LOD0"; TX = "T_CanopyScoutV2_"
t0 = time.time(); R = {}
def log(*a): print("[cs2_export %.0fs]" % (time.time()-t0), *a); sys.stdout.flush()
os.makedirs(OUT_M, exist_ok=True); os.makedirs(OUT_T, exist_ok=True)
sc = bpy.context.scene; vl = bpy.context.view_layer
for lc in vl.layer_collection.children: lc.exclude = lc.name in ("HAIR_IMPORT", "_UNUSED")
arm = C.arm(); arm.animation_data_clear()
for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
vl.update()

# ---- evaluated copies of every LOW part
exp = C.coll("EXPORT"); hig = C.coll("HIGH")
for cc in (exp, hig):
    for o in list(cc.objects): C.kill(o.name)
dg = bpy.context.evaluated_depsgraph_get(); parts = []
SUBD = ("CS2_Jacket", "CS2_Trousers", "CS2_Top", "CS2_Glove_L", "CS2_Glove_R", "CS2_Hat", "CS2_Boot_L", "CS2_Boot_R", "CS2_HairCap", "CS2_SleeveRoll_L", "CS2_SleeveRoll_R", "CS2_Rope")
highs = []
for o in sorted(bpy.data.collections["LOW"].objects, key=lambda o: o.name):
    if o.type != 'MESH': continue
    for m in o.modifiers:
        if m.type == 'ARMATURE': m.show_viewport = False
    dg.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    for m in o.modifiers:
        if m.type == 'ARMATURE': m.show_viewport = True
    if "Channel0" not in me.uv_layers:
        me.uv_layers.new(name="Channel0"); fl = me.attributes.new("needs_uv", 'BOOLEAN', 'FACE'); fl.data.foreach_set("value", [True]*len(me.polygons))
    c = o.copy(); c.data = me; c.modifiers.clear(); c.name = "X_" + o.name; exp.objects.link(c)
    for cc in c.users_collection:
        if cc != exp: cc.objects.unlink(c)
    parts.append(c)
    continue                                               # surface detail comes from the materials (self bake); only stitches and hair use a high source
    h = o.copy(); h.data = me.copy(); h.modifiers.clear(); h.name = "H_" + o.name; h.parent = None; hig.objects.link(h)
    for cc in h.users_collection:
        if cc != hig: cc.objects.unlink(h)
    for p in h.data.polygons: p.use_smooth = True
    if o.name in SUBD:
        sm = h.modifiers.new("Subsurf", 'SUBSURF'); sm.levels = 2; sm.render_levels = 2; sm.boundary_smooth = 'PRESERVE_CORNERS'
    highs.append(h)
for nme in ("CS2_Stitch", "HairHigh", "HairHighMirror"):
    if nme in bpy.data.objects: highs.append(bpy.data.objects[nme])
R["parts"] = len(parts); R["part_tris"] = {}
for c in parts:
    c.data.calc_loop_triangles(); R["part_tris"][c.name[2:]] = len(c.data.loop_triangles)
for o in bpy.context.selected_objects: o.select_set(False)
for c in parts: c.select_set(True)
vl.objects.active = next(p for p in parts if p.name == "X_CS2_Body")
bpy.ops.object.join()
ob = vl.objects.active; ob.name = NAME; ob.data.name = NAME; me = ob.data
ob.parent = arm; md = ob.modifiers.new("Armature", 'ARMATURE'); md.object = arm
if me.shape_keys:
    ob.shape_key_clear()
# triangulate (fixed diagonal so baker and engine agree) + shading
bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='SHORT_EDGE', ngon_method='BEAUTY'); bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth = True
me.set_sharp_from_angle(angle=math.radians(62))
# weights: max 4 influences, normalised, deform bones only
gi = {g.index: g for g in ob.vertex_groups}; over = 0; hipg = ob.vertex_groups.get("CC_Base_Hip") or ob.vertex_groups[0]
for v in me.vertices:
    gs = sorted(((g.weight, g.group) for g in v.groups if gi[g.group].name in arm.data.bones), reverse=True)
    for g in v.groups:
        if gi[g.group].name not in arm.data.bones: gi[g.group].remove([v.index])
    if len(gs) > 4:
        over += 1
        for w, g in gs[4:]: gi[g].remove([v.index])
        gs = gs[:4]
    tot = sum(w for w, g in gs)
    if tot <= 0: hipg.add([v.index], 1.0, 'REPLACE'); continue
    for w, g in gs: gi[g].add([v.index], w/tot, 'REPLACE')
R["verts_over4_trimmed"] = over
for g in list(ob.vertex_groups):
    if g.name not in arm.data.bones: ob.vertex_groups.remove(g)
log("joined", len(me.polygons), "tris", len(me.vertices), "verts")

# ---- atlas UVs: keep the CC unwrap on body-derived shells and the hair strips, project only the generated parts
uvm = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
n = len(me.loops); buf = np.empty(n*2, np.float32); me.uv_layers["Channel0"].data.foreach_get("uv", buf); me.uv_layers["UVMap"].data.foreach_set("uv", buf)
me.uv_layers.active = me.uv_layers["UVMap"]; me.uv_layers["UVMap"].active_render = True
need = np.zeros(len(me.polygons), bool)
if "needs_uv" in me.attributes: me.attributes["needs_uv"].data.foreach_get("value", need)
me.polygons.foreach_set("select", need); R["faces_projected"] = int(need.sum())
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='FACE')
bpy.ops.uv.smart_project(angle_limit=math.radians(72), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.average_islands_scale()
bpy.ops.object.mode_set(mode='OBJECT')
uv = np.empty(n*2, np.float32); uvm = me.uv_layers["UVMap"]; uvm.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
pri = {"CS2_SkinHead": 1.9, "CS2_Eye": 2.4, "CS2_hat": 1.15, "CS2_sole": 0.6}
for p in me.polygons:
    s = pri.get(me.materials[p.material_index].name, 1.0)
    if s != 1.0:
        li = list(p.loop_indices); uv[li] = uv[li]*s
uvm.data.foreach_set("uv", uv.ravel())
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
gap = max(4, SIZE//256)
try: bpy.ops.uv.pack_islands(rotate=True, rotate_method='CARDINAL', margin_method='FRACTION', margin=gap/(2*SIZE), shape_method='CONCAVE')
except Exception as e:
    log("concave pack failed", e); bpy.ops.uv.pack_islands(rotate=True, margin=0.002)
bpy.ops.object.mode_set(mode='OBJECT')
uv = np.empty(n*2, np.float32); uvm = me.uv_layers["UVMap"]; uvm.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
tri = np.empty(len(me.polygons)*3, np.int32); me.polygons.foreach_get("vertices", tri)
a_, b_, c_ = uv[0::3], uv[1::3], uv[2::3]
R["uv_area_sum"] = round(float(np.abs((b_[:, 0]-a_[:, 0])*(c_[:, 1]-a_[:, 1]) - (c_[:, 0]-a_[:, 0])*(b_[:, 1]-a_[:, 1])).sum()/2), 4)
R["uv_min"] = uv.min(0).round(4).tolist(); R["uv_max"] = uv.max(0).round(4).tolist()
try:
    import bx_uvbake as ub
    q = ub.uv_qa(ob, tex_res=SIZE, uv_map="UVMap", analysis_res=1024)
    R["uv_qa"] = {k: (round(v, 4) if isinstance(v, float) else v) for k, v in q.items() if isinstance(v, (int, float, str, bool))}
    R["uv_verdict"] = ub.uv_verdict(q, "game")
    ub.uv_layout_image(ob, os.path.join(REV, "uv_layout.png"), res=1024, uv_map="UVMap")
except Exception as e:
    R["uv_qa_error"] = repr(e)[:300]
log("uv packed", R.get("uv_qa", R["uv_area_sum"]))

def new_img(name, alpha=False, cs='sRGB', fl=False):
    old = bpy.data.images.get(name)
    if old: bpy.data.images.remove(old)
    im = bpy.data.images.new(name, SIZE, SIZE, alpha=alpha, float_buffer=fl); im.colorspace_settings.name = cs; return im
def px(im): a = np.empty(SIZE*SIZE*4, np.float32); im.pixels.foreach_get(a); return a.reshape(SIZE, SIZE, 4)

if "--nobake" not in args:
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 1; bk = sc.render.bake; bk.margin = max(8, SIZE//128); bk.use_clear = True
    bk.use_selected_to_active = False
    for o in bpy.context.selected_objects: o.select_set(False)
    ob.select_set(True); vl.objects.active = ob
    hr = {o.name: o.hide_render for o in sc.objects}
    for o in sc.objects:
        if o != ob: o.hide_render = True
    def target(im):
        for m in me.materials:
            nt = m.node_tree; nd = nt.nodes.get("CS_BAKE") or nt.nodes.new("ShaderNodeTexImage"); nd.name = "CS_BAKE"; nd.image = im
            for x in nt.nodes: x.select = False
            nd.select = True; nt.nodes.active = nd
    def bake(**kw):
        r = bpy.ops.object.bake(**kw)
        if 'FINISHED' not in r: raise SystemExit("bake %s returned %s" % (kw.get("type"), r))
    bc = new_img(TX + "BaseColor"); target(bc); bake(type='DIFFUSE', pass_filter={'COLOR'}); log("basecolor baked")
    st = bpy.data.objects.get("CS2_Stitch")
    def s2a(srcs, **kw):
        for o in bpy.context.selected_objects: o.select_set(False)
        for h in srcs: h.hide_render = False; h.hide_viewport = False; h.hide_set(False); h.select_set(True)
        ob.select_set(True); vl.objects.active = ob
        bake(use_selected_to_active=True, use_cage=False, cage_extrusion=0.0045, margin=0, use_clear=False, **kw)   # margin 0: dilation would smear the 1 px stitches over their surroundings
        for h in srcs: h.hide_render = True; h.select_set(False)
        ob.select_set(True); vl.objects.active = ob
    if st: s2a([st], type='DIFFUSE', pass_filter={'COLOR'}, max_ray_distance=0.008); log("stitch colour baked")
    ro = new_img(TX + "Roughness", cs='Non-Color'); target(ro); bake(type='ROUGHNESS'); log("roughness baked")
    saved = []
    for m in me.materials:
        b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED"); mv = b.inputs["Metallic"].default_value
        saved.append((b, tuple(b.inputs["Emission Color"].default_value), b.inputs["Emission Strength"].default_value))
        b.inputs["Emission Color"].default_value = (mv, mv, mv, 1); b.inputs["Emission Strength"].default_value = 1.0
    mt = new_img(TX + "Metallic", cs='Non-Color'); target(mt); bake(type='EMIT'); log("metallic baked")
    for b, c, s in saved: b.inputs["Emission Color"].default_value = c; b.inputs["Emission Strength"].default_value = s
    sc.cycles.samples = 64
    ao = new_img(TX + "AO", cs='Non-Color'); target(ao); bake(type='AO'); log("ao baked")
    # tangent-space normals (OpenGL, Unity convention): material relief (folds, weave, grain) from the low itself, then stitches and the imported hairstyle on top
    sc.cycles.samples = 4; EXT = 0.0045; RAY = 0.011
    nm = new_img(TX + "Normal", cs='Non-Color', fl=True); nm.generated_color = (0.5, 0.5, 1.0, 1.0); target(nm)
    bake(type='NORMAL', normal_space='TANGENT', normal_r='POS_X', normal_g='POS_Y', normal_b='POS_Z'); log("normal self baked")
    if st: s2a([st], type='NORMAL', normal_space='TANGENT', normal_r='POS_X', normal_g='POS_Y', normal_b='POS_Z', max_ray_distance=RAY)
    log("normal baked")
    N = px(nm); A = px(ao); islands = A[..., 3] > 0.5 if A[..., 3].min() < 0.5 else np.ones((SIZE, SIZE), bool)
    v3 = N[..., :3]*2 - 1; ln = np.linalg.norm(v3, axis=2)
    flat = (np.abs(N[..., 0] - 0.5) < 0.004) & (np.abs(N[..., 1] - 0.5) < 0.004)
    R["normal_sanity"] = dict(inverted_pct=round(float((N[..., 2] < 0.5).mean()*100), 3), exact_flat_pct=round(float(flat.mean()*100), 2),
                              non_unit_pct=round(float((np.abs(ln - 1) > 0.08).mean()*100), 3), mean_tilt_deg=round(float(np.degrees(np.arccos(np.clip(v3[..., 2]/np.maximum(ln, 1e-6), -1, 1))).mean()), 2),
                              cage_extrusion_m=EXT, max_ray_m=RAY, samples=8)
    R["ao_sanity"] = dict(mean=round(float(A[..., 0].mean()), 3), black_pct=round(float((A[..., 0] < 0.05).mean()*100), 2), white_pct=round(float((A[..., 0] > 0.98).mean()*100), 2))
    for m in me.materials:
        nd = m.node_tree.nodes.get("CS_BAKE")
        if nd: m.node_tree.nodes.remove(nd)
    A[..., :3] = 0.55 + 0.45*np.clip(A[..., :3], 0, 1)**0.8; A[..., 3] = 1; ao.pixels.foreach_set(A.ravel())
    Rg = px(ro); Mt = px(mt); ms = new_img(TX + "MetallicSmoothness", alpha=True, cs='Non-Color'); ms.alpha_mode = 'STRAIGHT'
    Pm = np.zeros((SIZE, SIZE, 4), np.float32); Pm[..., 0] = Pm[..., 1] = Pm[..., 2] = Mt[..., 0]; Pm[..., 3] = np.clip(1.0 - Rg[..., 0], 0, 1)*0.6; ms.pixels.foreach_set(Pm.ravel())
    N[..., 3] = 1; nm8 = new_img(TX + "Normal8", cs='Non-Color'); nm8.pixels.foreach_set(np.clip(N, 0, 1).ravel())
    for im, nme, both in ((bc, "BaseColor", True), (ao, "AO", True), (ms, "MetallicSmoothness", True), (nm8, "Normal", True)):
        for d in ((OUT_M, OUT_T) if both else (OUT_T,)):
            im.filepath_raw = os.path.join(d, TX + nme + ".png"); im.file_format = 'PNG'; im.save()
    nm.filepath_raw = os.path.join(OUT_T, TX + "Normal_16.png"); nm.file_format = 'PNG'; nm.save()
    for im in (ro, mt): bpy.data.images.remove(im)
    for o in sc.objects: o.hide_render = hr.get(o.name, False)

# ---- single runtime material
mat = bpy.data.materials.get("M_CanopyScoutV2") or bpy.data.materials.new("M_CanopyScoutV2"); mat.use_nodes = True; nt = mat.node_tree
for x in list(nt.nodes):
    if x.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL"): nt.nodes.remove(x)
b = next(x for x in nt.nodes if x.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = 0.8
def tex(nme, cs):
    im = bpy.data.images.load(os.path.join(OUT_T, TX + nme + ".png"), check_existing=False); im.colorspace_settings.name = cs
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = im; return t
tb = tex("BaseColor", "sRGB"); ta = tex("AO", "Non-Color"); tn = tex("Normal", "Non-Color"); tm = tex("MetallicSmoothness", "Non-Color")
mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0
nt.links.new(tb.outputs[0], mix.inputs[6]); nt.links.new(ta.outputs[0], mix.inputs[7]); nt.links.new(mix.outputs[2], b.inputs["Base Color"])
nmn = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nmn.inputs["Color"]); nt.links.new(nmn.outputs[0], b.inputs["Normal"])
inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0; nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
nt.links.new(tm.outputs["Color"], b.inputs["Metallic"])
me.materials.clear(); me.materials.append(mat)
for p in me.polygons: p.material_index = 0
for nme in ("Channel0", "HairStrip"):
    if nme in me.uv_layers: me.uv_layers.remove(me.uv_layers[nme])
if "needs_uv" in me.attributes: me.attributes.remove(me.attributes["needs_uv"])
mat.use_backface_culling = False

# ---- stats, delivery gate, FBX
R.update(tris=len(me.polygons), verts=len(me.vertices), materials=len(me.materials), bones=len(arm.data.bones),
         used_groups=len({g.group for v in me.vertices for g in v.groups}), uv_layers=[u.name for u in me.uv_layers], texture_size=SIZE)
co = np.array([v.co[:] for v in me.vertices]); R["bounds_min"] = co.min(0).round(4).tolist(); R["bounds_max"] = co.max(0).round(4).tolist()
R["scale"] = [round(x, 4) for x in ob.scale] + [round(x, 4) for x in arm.scale]
try:
    import bx_audit
    g = bx_audit.deliverable([ob], profile="game", ground=0.0); R["gate"] = dict(passed=g["pass"], errors=g["errors"][:12], warnings=g["warnings"][:12])
except Exception as e: R["gate_error"] = repr(e)[:300]
for o in bpy.context.selected_objects: o.select_set(False)
arm.hide_set(False); arm.hide_viewport = False; arm.select_set(True); ob.select_set(True); vl.objects.active = arm
fbx = os.path.join(OUT_M, "CanopyScoutV2.fbx")
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False,
                         bake_anim=False, mesh_smooth_type='OFF', use_armature_deform_only=False, use_mesh_modifiers=False, path_mode='AUTO', use_tspace=True)
R["fbx_bytes"] = os.path.getsize(fbx); log("fbx written")
if "--norender" not in args:
    cs2_render.set_pose(38, 11); cs2_render.render(os.path.join(REV, "export"), collections=("EXPORT",), res=720, zmax=1.86, engine='BLENDER_EEVEE_NEXT'); cs2_render.set_pose(0, 0)
for h in highs:
    if h.name.startswith("H_"): h.hide_render = True; h.hide_viewport = True
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "SourceArt/Blender/backups/CanopyScoutV2_export_stage.blend"), copy=True)
json.dump(R, open(os.path.join(REV, "export_result.json"), "w"), indent=1)
print("RESULT " + json.dumps(R))
