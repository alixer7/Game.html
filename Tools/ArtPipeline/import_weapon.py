"""
Brings third-party CC0 weapon models into the project's weapon conventions (see weapon_kit.py):
origin at the trigger, barrel along -Y (Unity +Z), top +Z, right side -X, separate _Mag / _Bolt objects,
attach-point empties, LOD0-2, textures resized + packed (MetalSmooth: R metallic, G AO, A smoothness).

  blender -b -noaudio --python import_weapon.py -- AR5 <akm54.blend> <out_dir>
  blender -b -noaudio --python import_weapon.py -- SR3 <bolt_action_rifle_7_62_2k.gltf> <out_dir>
"""
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector, Matrix
argv = sys.argv[sys.argv.index("--") + 1:]
WID, SRC, OUT = argv[0], argv[1], argv[2]
os.makedirs(OUT, exist_ok=True)
scn = bpy.context.scene

def loose_parts(obj):
    bm = bmesh.new(); bm.from_mesh(obj.data); bm.verts.ensure_lookup_table()
    seen, parts = set(), []
    for v in bm.verts:
        if v.index in seen: continue
        stack, comp = [v], []; seen.add(v.index)
        while stack:
            a = stack.pop(); comp.append(a.index)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b.index not in seen: seen.add(b.index); stack.append(b)
        co = np.array([bm.verts[i].co[:] for i in comp])
        parts.append((comp, co.min(0), co.max(0)))
    bm.free(); return parts

def split(obj, vert_ids, name):
    """moves the given vertices (whole loose parts) into a new object."""
    bpy.context.view_layer.objects.active = obj
    for o in bpy.context.view_layer.objects: o.select_set(False)
    obj.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
    ids = set(vert_ids)
    for v in obj.data.vertices: v.select = v.index in ids
    for e in obj.data.edges: e.select = all(i in ids for i in e.vertices)
    for pl in obj.data.polygons: pl.select = all(i in ids for i in pl.vertices)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    new = [o for o in bpy.context.selected_objects if o != obj][0]; new.name = name; new.data.name = name
    return new

def join(objs, name):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name; return o

def transform_all(objs, M):
    for o in objs: o.data.transform(M); o.matrix_world = Matrix.Identity(4)

def save_tex(path_or_img, out, size=2048):
    from PIL import Image
    im = Image.open(path_or_img) if isinstance(path_or_img, str) else path_or_img
    im = im.convert("RGB").resize((size, size), Image.LANCZOS); im.save(out, quality=93) if out.endswith(".jpg") else im.save(out)

if WID == "AR5":
    bpy.ops.wm.open_mainfile(filepath=SRC)
    body = next(o for o in bpy.data.objects if o.type == 'MESH')
    for o in bpy.context.view_layer.objects: o.select_set(False)
    body.select_set(True); bpy.context.view_layer.objects.active = body
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    parts = loose_parts(body)
    mag_ids = [i for comp, mn, mx in parts if mn[2] < -0.2 and mx[2] < 0 for i in comp]              # curved magazine
    bolt_ids = [i for comp, mn, mx in parts if mx[0] > 0.03 and mn[1] < 0 and mx[1] > 0.25 for i in comp]  # carrier + handle (right side)
    mag = split(body, mag_ids, "AR5_Mag")
    bolt = split(body, bolt_ids, "AR5_Bolt") if bolt_ids else None
    objs = [body, mag] + ([bolt] if bolt else [])
    # source: muzzle +Y, right +X  -> ours: muzzle -Y, right -X  (rotate 180 deg about Z); origin at trigger
    trig_f, trig_u = -0.133, -0.047
    transform_all(objs, Matrix.Rotation(math.pi, 4, 'Z') @ Matrix.Translation((0, -trig_f, -trig_u)))
    S = {"Muzzle": (0.623, 0.047, 0), "Grip_R": (-0.045, -0.03, 0), "Grip_L": (0.30, 0.02, 0), "Sight": (0.168, 0.095, 0),
         "MagWell": (0.133, 0.025, 0), "Eject": (0.13, 0.075, -0.016)}
    # textures (4K packed in the .blend)
    from PIL import Image
    imgs = {}
    for im in bpy.data.images:
        if im.packed_file is None: continue
        p = os.path.join(OUT, "_src_" + im.name); im.filepath_raw = p; im.save()
        imgs[im.name] = p
    bc = Image.open(imgs["Material_BaseColor.png"]).convert("RGB")
    ao = Image.open(imgs["Material_AmbientOcclusion.png"]).convert("L")
    met = Image.open(imgs["Material_Metallic.png"]).convert("L")
    rough = Image.open(imgs["Material_Roughness.png"]).convert("L")
    nrm = Image.open(imgs["Material_Normal.png"]).convert("RGB")
    sz = 2048
    bcA = np.asarray(bc.resize((sz, sz), Image.LANCZOS)).astype(np.float32) / 255
    aoA = np.asarray(ao.resize((sz, sz), Image.LANCZOS)).astype(np.float32) / 255
    bcA *= (0.55 + 0.45 * aoA)[..., None]
    Image.fromarray((bcA * 255).astype(np.uint8)).save(os.path.join(OUT, f"T_{WID}_BaseColor.jpg"), quality=93)
    ms = np.zeros((sz, sz, 4), np.uint8)
    ms[..., 0] = np.asarray(met.resize((sz, sz), Image.LANCZOS)); ms[..., 1] = np.asarray(ao.resize((sz, sz), Image.LANCZOS))
    ms[..., 3] = 255 - np.asarray(rough.resize((sz, sz), Image.LANCZOS))
    Image.fromarray(ms, "RGBA").save(os.path.join(OUT, f"T_{WID}_MetalSmooth.png"))
    nrm.resize((sz, sz), Image.LANCZOS).save(os.path.join(OUT, f"T_{WID}_Normal.png"))
    for p in imgs.values(): os.remove(p)
    body.name = "AR5_LOD0"; body.data.name = "AR5_LOD0"
    for o in objs:
        for sl in o.material_slots: sl.material.name = "M_AR5"
    mats = {"M_AR5": objs}
elif WID == "SR3":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=SRC)
    meshes = {o.name.replace("bolt_action_rifle_7_62", "").strip("_") or "body": o for o in bpy.data.objects if o.type == 'MESH'}
    for o in bpy.data.objects:
        if o.type == 'MESH':
            for x in bpy.context.view_layer.objects: x.select_set(False)
            o.select_set(True); bpy.context.view_layer.objects.active = o
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    body = join([meshes["body"], meshes["scope"], meshes["wrap"], meshes["trigger"]], "SR3_LOD0")
    bolt = join([meshes["bolt_a"], meshes["bolt_b"]], "SR3_Bolt")
    mag = meshes["bullet_54mm"]; mag.name = "SR3_Mag"; mag.data.name = "SR3_Mag"
    objs = [body, mag, bolt]
    trig_f, trig_u = -0.288, -0.01
    # source: muzzle +X, right -Y -> ours: muzzle -Y, right -X : (x, y) -> (y, -x), origin at trigger
    transform_all(objs, Matrix.Rotation(-math.pi / 2, 4, 'Z') @ Matrix.Translation((-trig_f, 0, -trig_u)))
    vs = [v.co for v in body.data.vertices if -v.co.y > 0.86]
    mu = sum(v.z for v in vs) / max(1, len(vs))
    S = {"Muzzle": (0.884, mu, 0), "Grip_R": (-0.07, -0.02, 0), "Grip_L": (0.27, -0.005, 0), "Sight": (0.027, 0.081, 0.007),
         "MagWell": (0.088, 0.04, 0), "Eject": (0.08, 0.045, -0.012)}
    tdir = os.path.join(os.path.dirname(SRC), "textures")
    from PIL import Image
    for key, pre in (("Body", "bolt_action_rifle_7_62_"), ("Acc", "bolt_action_rifle_7_62_accesories_")):
        bc = Image.open(os.path.join(tdir, pre + "diff_2k.jpg")).convert("RGB")
        arm = np.asarray(Image.open(os.path.join(tdir, pre + "arm_2k.jpg")).convert("RGB")).astype(np.float32) / 255
        bcA = np.asarray(bc).astype(np.float32) / 255 * (0.55 + 0.45 * arm[..., 0])[..., None]
        Image.fromarray((bcA * 255).astype(np.uint8)).save(os.path.join(OUT, f"T_{WID}_{key}_BaseColor.jpg"), quality=93)
        ms = np.zeros(arm.shape[:2] + (4,), np.uint8)
        ms[..., 0] = (arm[..., 2] * 255).astype(np.uint8); ms[..., 1] = (arm[..., 0] * 255).astype(np.uint8); ms[..., 3] = ((1 - arm[..., 1]) * 255).astype(np.uint8)
        Image.fromarray(ms, "RGBA").save(os.path.join(OUT, f"T_{WID}_{key}_MetalSmooth.png"))
        Image.open(os.path.join(tdir, pre + "nor_gl_2k.jpg")).convert("RGB").save(os.path.join(OUT, f"T_{WID}_{key}_Normal.png"))
    # material names become the Unity material slots: M_SR3_Body / M_SR3_Acc (glass shares Acc)
    acc = body_m = None
    for o in objs:
        for s in o.material_slots:
            if s.material is None: continue
            if "accesories" in s.material.name:
                acc = acc or s.material; s.material = acc; acc.name = "M_SR3_Acc"
            else:
                body_m = body_m or s.material; s.material = body_m; body_m.name = "M_SR3_Body"

# LODs, attach points, export
scn = bpy.context.scene   # (opening a .blend replaced the scene captured at start-up)
body = objs[0]
lods = [body]
for i, r in ((1, 0.45), (2, 0.15)):
    l = body.copy(); l.data = body.data.copy(); scn.collection.objects.link(l); l.name = f"{WID}_LOD{i}"; l.data.name = l.name
    for x in bpy.context.view_layer.objects: x.select_set(False)
    l.select_set(True); bpy.context.view_layer.objects.active = l
    d = l.modifiers.new("Dec", 'DECIMATE'); d.ratio = r; bpy.ops.object.modifier_apply(modifier="Dec"); lods.append(l)
root = bpy.data.objects.new(WID, None); scn.collection.objects.link(root)
for o in lods + objs[1:]: o.parent = root
for n, (f, u, x) in S.items():
    e = bpy.data.objects.new(n, None); e.location = (x, -f, u); scn.collection.objects.link(e); e.parent = root
for o in lods + objs[1:]: print("PART", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons), [s.material.name for s in o.material_slots if s.material])
for x in bpy.context.view_layer.objects: x.select_set(False)
for o in [root] + list(root.children): o.select_set(True)
bpy.context.view_layer.objects.active = root
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"{WID}.fbx"), use_selection=True, object_types={'EMPTY', 'MESH'},
                         apply_scale_options='FBX_SCALE_ALL', bake_anim=False, path_mode='STRIP', mesh_smooth_type='OFF')
print("EXPORTED", WID)
