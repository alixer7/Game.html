"""
Blender (4.x, background) pipeline for the Rocketbox military avatars -> mobile-ready game soldiers.

  blender -b -noaudio --python soldier_blender.py -- <src.fbx> <out_dir> <AvatarName> [--arms] [--preview out.png]

Steps
  1. import the 3ds Max Biped FBX, convert to metres, drop the 'Footsteps' helper and the 26 facial bones
     (their weights are merged into the head; eyes are kept)  -> 52 bones
  2. fix the Biped hierarchy for Unity Humanoid: thighs -> Pelvis, clavicles -> Spine2
  3. bake a true T-pose as the rest pose (arms horizontal, legs straight) so every animation source
     (Rocketbox mocap, CMU mocap) retargets through Unity's Humanoid muscle space without offsets
  4. merge the 4-5 materials into one 2048 atlas (UV remap; layout from soldier_textures.py)
  5. LOD0 (original), LOD1 (~40 %), LOD2 (~12 %) skinned meshes sharing the skeleton; meshes are named
     <Avatar>_LODn so Unity builds the LODGroup automatically on import
  6. optional: first-person arms mesh (forearms + gloved hands + lower sleeves) for the FPS viewmodel
"""
import bpy, bmesh, sys, os, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, NAME = argv[0], argv[1], argv[2]
MAKE_ARMS = "--arms" in argv
PREVIEW = argv[argv.index("--preview") + 1] if "--preview" in argv else None
os.makedirs(OUT, exist_ok=True)

ATLAS = 2048.0
CELLS = {"body": (0, 0, 1024), "head": (1024, 0, 1024), "helmet": (0, 1024, 512),
         "accessory": (512, 1024, 512), "equipment": (1024, 1024, 1024)}
KEEP_HEAD_CHILDREN = {"Bip01 LEye", "Bip01 REye"}
ARM_BONE_KEYS = ("UpperArm", "Forearm", "Hand", "Finger")
LOD_RATIOS = [1.0, 0.40, 0.12]

def part_of(mat_name):
    n = mat_name.lower()
    for k in ("body", "head", "helmet", "equipment"):
        if n.endswith("_" + k) or ("_" + k + "_") in n or n.endswith(k): return k
    if "knife" in n or "pistol" in n: return "accessory"
    return "body"

def set_mode(obj, mode):
    bpy.context.view_layer.objects.active = obj
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    for o in bpy.context.view_layer.objects: o.select_set(False)
    obj.select_set(True)
    if mode != 'OBJECT': bpy.ops.object.mode_set(mode=mode)

# ------------------------------------------------------------------ 1. import + cleanup
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC, automatic_bone_orientation=False, ignore_leaf_bones=False)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in list(bpy.data.objects):
    if o.type == 'EMPTY': bpy.data.objects.remove(o, do_unlink=True)
arm.animation_data_clear()
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
arm.name = "Bip01"; arm.data.name = "Bip01"

# metres, identity transforms (mesh geometry is already in world metres)
for m in meshes:
    mw = m.matrix_world.copy(); m.parent = None; m.matrix_world = mw
set_mode(arm, 'OBJECT')
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for m in meshes:
    set_mode(m, 'OBJECT'); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    m.parent = arm; m.matrix_parent_inverse.identity()
    for mod in m.modifiers:
        if mod.type == 'ARMATURE': mod.object = arm

# facial bones -> merge weights into the head
head = arm.data.bones["Bip01 Head"]
facial = [b.name for b in head.children_recursive if b.name not in KEEP_HEAD_CHILDREN]
for m in meshes:
    hv = m.vertex_groups.get("Bip01 Head") or m.vertex_groups.new(name="Bip01 Head")
    for fname in facial:
        vg = m.vertex_groups.get(fname)
        if vg is None: continue
        for v in m.data.vertices:
            for g in v.groups:
                if g.group == vg.index and g.weight > 0: hv.add([v.index], g.weight, 'ADD')
        m.vertex_groups.remove(vg)
set_mode(arm, 'EDIT')
eb = arm.data.edit_bones
for fname in facial:
    if fname in eb: eb.remove(eb[fname])
# ------------------------------------------------------------------ 2. Humanoid-friendly hierarchy
for side in ("L", "R"):
    eb[f"Bip01 {side} Thigh"].use_connect = False
    eb[f"Bip01 {side} Thigh"].parent = eb["Bip01 Pelvis"]
    eb[f"Bip01 {side} Clavicle"].use_connect = False
    eb[f"Bip01 {side} Clavicle"].parent = eb["Bip01 Spine2"]
bpy.ops.object.mode_set(mode='OBJECT')

# ------------------------------------------------------------------ 3. T-pose as rest pose
def tpose(armature):
    set_mode(armature, 'POSE')
    pbs = armature.pose.bones
    for pb in pbs:
        pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    bpy.context.view_layer.update()
    def align(bone, child, target):
        pb, cb = pbs[bone], pbs[child]
        cur = cb.head - pb.head
        if cur.length < 1e-6: return
        rot = cur.normalized().rotation_difference(Vector(target).normalized())
        T = Matrix.Translation(pb.head)
        pb.matrix = T @ rot.to_matrix().to_4x4() @ T.inverted() @ pb.matrix
        bpy.context.view_layer.update()
    for s, x in (("L", 1.0), ("R", -1.0)):
        align(f"Bip01 {s} Thigh", f"Bip01 {s} Calf", (0, 0, -1))
        align(f"Bip01 {s} Calf", f"Bip01 {s} Foot", (0, 0, -1))
        align(f"Bip01 {s} Clavicle", f"Bip01 {s} UpperArm", (x, 0.0, -0.08))
        align(f"Bip01 {s} UpperArm", f"Bip01 {s} Forearm", (x, 0, 0))
        align(f"Bip01 {s} Forearm", f"Bip01 {s} Hand", (x, 0, 0))
        align(f"Bip01 {s} Hand", f"Bip01 {s} Finger2", (x, 0, 0))
    bpy.ops.object.mode_set(mode='OBJECT')

tpose(arm)
for m in meshes:
    set_mode(m, 'OBJECT')
    mod = next(md for md in m.modifiers if md.type == 'ARMATURE')
    bpy.ops.object.modifier_apply(modifier=mod.name)
set_mode(arm, 'POSE')
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode='OBJECT')
for m in meshes:
    mod = m.modifiers.new("Armature", 'ARMATURE'); mod.object = arm

# ------------------------------------------------------------------ 4. single atlas material
body = meshes[0] if len(meshes) == 1 else None
if len(meshes) > 1:
    set_mode(meshes[0], 'OBJECT')
    for m in meshes[1:]: m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.join()
body = meshes[0]
me = body.data
uv = me.uv_layers[0].data
for p in me.polygons:
    x0, y0, size = CELLS[part_of(me.materials[p.material_index].name)]
    for li in p.loop_indices:
        u, v = uv[li].uv
        uv[li].uv = ((x0 + u * size) / ATLAS, 1.0 - (y0 + (1.0 - v) * size) / ATLAS)
    p.material_index = 0
mat = bpy.data.materials.new("M_Soldier"); mat.use_nodes = True
me.materials.clear(); me.materials.append(mat)
tex_dir = os.path.join(OUT, "Textures")
bc = os.path.join(tex_dir, f"T_{NAME}_BaseColor_Blue.jpg")
if os.path.exists(bc):
    nt = mat.node_tree; bsdf = nt.nodes["Principled BSDF"]
    ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = bpy.data.images.load(bc)
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nm = os.path.join(tex_dir, f"T_{NAME}_Normal.png")
    if os.path.exists(nm):
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = bpy.data.images.load(nm); tn.image.colorspace_settings.name = 'Non-Color'
        nmap = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = 0.7

# ------------------------------------------------------------------ 5. LODs
lods = []
base_tris = sum(len(p.vertices) - 2 for p in me.polygons)
for i, r in enumerate(LOD_RATIOS):
    if i == 0:
        lod = body
    else:
        lod = body.copy(); lod.data = body.data.copy(); bpy.context.collection.objects.link(lod)
        set_mode(lod, 'OBJECT')
        dec = lod.modifiers.new("Dec", 'DECIMATE'); dec.ratio = r; dec.use_collapse_triangulate = True
        bpy.ops.object.modifier_move_to_index(modifier="Dec", index=0)
        bpy.ops.object.modifier_apply(modifier="Dec")
        if lod.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
        bpy.ops.object.shade_smooth()
    lod.name = f"{NAME}_LOD{i}"; lod.data.name = f"{NAME}_LOD{i}"
    lods.append(lod)
for lod in lods:
    print("LOD", lod.name, sum(len(p.vertices) - 2 for p in lod.data.polygons), "tris", len(arm.data.bones), "bones")

def export(path, objs):
    bpy.ops.object.mode_set(mode='OBJECT') if bpy.context.object and bpy.context.object.mode != 'OBJECT' else None
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
                             apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False, bake_anim=False,
                             use_mesh_modifiers=False, mesh_smooth_type='OFF', path_mode='STRIP',
                             use_armature_deform_only=False, armature_nodetype='NULL')

export(os.path.join(OUT, f"{NAME}.fbx"), [arm] + lods)

# ------------------------------------------------------------------ 6. first-person arms
if MAKE_ARMS:
    arms = body.copy(); arms.data = body.data.copy(); bpy.context.collection.objects.link(arms)
    arms.name = "FP_Arms"; arms.data.name = "FP_Arms"
    vg_arm = {vg.index for vg in arms.vertex_groups if any(k in vg.name for k in ARM_BONE_KEYS)}
    upper = {vg.index for vg in arms.vertex_groups if "UpperArm" in vg.name}
    bm = bmesh.new(); bm.from_mesh(arms.data)
    dl = bm.verts.layers.deform.active
    kill = []
    for v in bm.verts:
        w = v[dl]
        s = sum(wt for g, wt in w.items() if g in vg_arm)
        su = sum(wt for g, wt in w.items() if g in upper)
        # keep forearm/hand fully, the upper arm only near the elbow (nothing near the shoulder pad / vest)
        tot = max(sum(w.values()), 1e-6)
        keep = s / tot > 0.6 and not (su / tot > 0.85 and abs(v.co.x) < 0.40)
        if not keep: kill.append(v)
    bmesh.ops.delete(bm, geom=kill, context='VERTS')
    bm.to_mesh(arms.data); bm.free()
    print("ARMS tris", sum(len(p.vertices) - 2 for p in arms.data.polygons))
    export(os.path.join(OUT, "FP_Arms.fbx"), [arm, arms])

# ------------------------------------------------------------------ preview render (Cycles CPU)
if PREVIEW:
    for o in lods[1:]: o.hide_render = True
    if MAKE_ARMS: arms.hide_render = True
    scn = bpy.context.scene
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 24; scn.cycles.device = "CPU"; scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 640, 720
    world = bpy.data.worlds.new("W"); scn.world = world; world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.68, 1); world.node_tree.nodes["Background"].inputs[1].default_value = 0.8
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(30)); scn.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.1
    # front (-Y) and three-quarter views side by side via two renders stitched
    shots = [((0, -4, 0.95), (math.radians(90), 0, 0)), ((3.0, -2.6, 0.95), (math.radians(90), 0, math.radians(49)))]
    import numpy as np
    imgs = []
    for k, (loc, rot) in enumerate(shots):
        cam.location = loc; cam.rotation_euler = rot
        p = PREVIEW.replace(".png", f"_{k}.png"); scn.render.filepath = p
        bpy.ops.render.render(write_still=True); imgs.append(p)
    print("PREVIEW", imgs)
