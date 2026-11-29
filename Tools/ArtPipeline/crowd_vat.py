"""
Vertex Animation Texture (VAT) bake for the far crowd (render tiers 2 and 3, GPU instanced).

  blender -b -noaudio --python crowd_vat.py -- <soldier.fbx> <anim_dir> <out_dir>

* the soldier's LOD2 is decimated again into two crowd meshes (high ~600 tris, low ~220 tris)
* every crowd clip is retargeted onto the soldier skeleton by world-space rotation deltas (all rigs share a
  T-pose rest facing -Y, see anim_blender.py), Rocketbox and CMU sources alike, and played in place
* per frame, the skinned positions and normals of every (split) vertex are written as half floats
Output per mesh: <name>.bytes  (little endian)
  int32 magic 0x56415431 'VAT1', int32 vertexCount, int32 indexCount, int32 frameCount
  float32[vertexCount*3] bind positions (Unity space), float32[vertexCount*2] uv0, int32[indexCount] triangles
  float16[frameCount*vertexCount*4] positions (xyz, w=1)  -- row = frame, column = vertex
  float16[frameCount*vertexCount*4] normals   (xyz, w=0)
and crowd_vat.json: clip table (clip key -> first row, frame count, loop) shared by both meshes.
Unity space conversion (Blender FBX export -Z forward / Y up, then Unity's X flip): (x, y, z) -> (-x, z, -y).
"""
import bpy, sys, os, json, math, struct
import numpy as np
from mathutils import Matrix, Vector, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
SOLDIER, ANIMS, OUT = argv[0], argv[1], argv[2]
os.makedirs(OUT, exist_ok=True)
# clip key (= InstancedCrowdRenderer clip value * 2) -> (file, frames to sample, loop, frame window 0..1)
CLIPS = [
    (0, "A_Idle", 8, True, (0.0, 0.5)),
    (2, "A_Walk", 16, True, (0.0, 1.0)),
    (4, "A_Run", 12, True, (0.0, 1.0)),
    (5, "A_Sprint", 10, True, (0.0, 1.0)),
    (6, "A_CrouchIdle", 6, True, (0.0, 0.5)),
    (7, "A_CrouchWalk", 16, True, (0.0, 1.0)),
    (8, "A_ProneIdle", 4, True, (0.0, 1.0)),
    (9, "A_ProneCrawl", 16, True, (0.0, 1.0)),
    (10, "A_ProneIdle", 1, False, (0.5, 0.5)),       # incapacitated: lying
    (12, "A_DeathForward", 1, False, (1.0, 1.0)),    # dead: final pose
]
CMU2BIP = {
    "Hips": "Bip01 Pelvis", "LowerBack": "Bip01 Spine", "Spine": "Bip01 Spine1", "Spine1": "Bip01 Spine2", "Neck": "Bip01 Neck",
    "Head": "Bip01 Head", "LeftShoulder": "Bip01 L Clavicle", "LeftArm": "Bip01 L UpperArm", "LeftForeArm": "Bip01 L Forearm",
    "LeftHand": "Bip01 L Hand", "RightShoulder": "Bip01 R Clavicle", "RightArm": "Bip01 R UpperArm", "RightForeArm": "Bip01 R Forearm",
    "RightHand": "Bip01 R Hand", "LeftUpLeg": "Bip01 L Thigh", "LeftLeg": "Bip01 L Calf", "LeftFoot": "Bip01 L Foot",
    "LeftToeBase": "Bip01 L Toe0", "RightUpLeg": "Bip01 R Thigh", "RightLeg": "Bip01 R Calf", "RightFoot": "Bip01 R Foot",
    "RightToeBase": "Bip01 R Toe0",
}

bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene; scn.render.fps = 30
bpy.ops.import_scene.fbx(filepath=SOLDIER)
tgt = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
tgt.name = "TGT"
lod2 = next(o for o in bpy.data.objects if o.type == 'MESH' and o.name.endswith("LOD2"))
for o in list(bpy.data.objects):
    if o.type == 'MESH' and o != lod2: bpy.data.objects.remove(o, do_unlink=True)

def crowd_mesh(name, ratio):
    m = lod2.copy(); m.data = lod2.data.copy(); scn.collection.objects.link(m); m.name = name
    for o in bpy.context.view_layer.objects: o.select_set(False)
    m.select_set(True); bpy.context.view_layer.objects.active = m
    d = m.modifiers.new("Dec", 'DECIMATE'); d.ratio = ratio; d.use_collapse_triangulate = True
    bpy.ops.object.modifier_move_to_index(modifier="Dec", index=0); bpy.ops.object.modifier_apply(modifier="Dec")
    tri = m.modifiers.new("Tri", 'TRIANGULATE'); bpy.ops.object.modifier_move_to_index(modifier="Tri", index=0); bpy.ops.object.modifier_apply(modifier="Tri")
    return m
meshes = {"CrowdHigh": crowd_mesh("CrowdHigh", 0.35), "CrowdLow": crowd_mesh("CrowdLow", 0.12)}
bpy.data.objects.remove(lod2, do_unlink=True)

# split vertices by uv (what the GPU will see): key (vertex index, rounded uv)
layouts = {}
for name, m in meshes.items():
    me = m.data; uv = me.uv_layers[0].data
    keymap, verts, uvs, tris = {}, [], [], []
    for p in me.polygons:
        idx = []
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index; u = tuple(round(c, 5) for c in uv[li].uv)
            k = (vi, u)
            if k not in keymap: keymap[k] = len(verts); verts.append(vi); uvs.append(u)
            idx.append(keymap[k])
        tris.append(idx[:3])
    layouts[name] = (np.array(verts), np.array(uvs, np.float32), np.array(tris, np.int32))
    print("MESH", name, len(verts), "verts", len(tris), "tris")

rest_t = {b.name: b.matrix_local.copy() for b in tgt.data.bones}
hip_t = rest_t["Bip01 Pelvis"].to_translation().z

def load_src(clip):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(ANIMS, clip + ".fbx"))
    src = next(o for o in bpy.data.objects if o not in before and o.type == 'ARMATURE')
    for o in list(bpy.data.objects):
        if o not in before and o != src: bpy.data.objects.remove(o, do_unlink=True)
    return src

order = []
def walk(b):
    order.append(b.name)
    for c in b.children: walk(c)
for r in [b for b in tgt.data.bones if b.parent is None]: walk(r)

def retarget(src, frame):
    """World-space rotation-delta retarget (both rests are T-poses facing -Y), hips kept in place, height scaled."""
    scn.frame_set(frame)
    biped = "Bip01 Pelvis" in src.pose.bones
    mapping = {n: n for n in src.pose.bones.keys() if n in tgt.pose.bones} if biped else {v: k for k, v in CMU2BIP.items() if k in src.pose.bones}
    src_root = "Bip01 Pelvis" if biped else "Hips"
    Ms, Mt = src.matrix_world, tgt.matrix_world
    Mti = Mt.inverted()
    rest_s = {b.name: Ms @ b.matrix_local for b in src.data.bones}
    rest_tw = {n: Mt @ m for n, m in rest_t.items()}
    # skeleton scale from leg length (hip joint -> ankle): CMU rests have the hips at the origin, so a hip
    # height ratio would be meaningless; poses are measured from the floor (z = 0) in both sources
    sl = ("Bip01 L Thigh", "Bip01 L Foot") if biped else ("LeftUpLeg", "LeftFoot")
    hs = (rest_s[sl[0]].to_translation() - rest_s[sl[1]].to_translation()).length
    ht = (rest_tw["Bip01 L Thigh"].to_translation() - rest_tw["Bip01 L Foot"].to_translation()).length
    world = {}
    for n in order:
        sname = mapping.get(n)
        if sname is None: continue
        qs = (Ms @ src.pose.bones[sname].matrix).decompose()[1]
        world[n] = qs @ rest_s[sname].decompose()[1].inverted() @ rest_tw[n].decompose()[1]
    pose_w = {}
    for n in order:
        b = tgt.data.bones[n]
        if b.parent is None:
            ph = (Ms @ src.pose.bones[mapping.get(n, src_root)].matrix).to_translation()
            h = rest_tw[n].to_translation()
            loc = Vector((h.x, h.y, ph.z * ht / max(hs, 1e-3)))
            pose_w[n] = Matrix.LocRotScale(loc, world.get(n, rest_tw[n].to_quaternion()), Vector((1, 1, 1)))
            continue
        local_rest = rest_tw[b.parent.name].inverted() @ rest_tw[n]
        chained = pose_w[b.parent.name] @ local_rest
        pose_w[n] = Matrix.LocRotScale(chained.to_translation(), world[n], Vector((1, 1, 1))) if n in world else chained
    for n in order:
        b = tgt.data.bones[n]
        pose = Mti @ pose_w[n]
        if b.parent: basis = (rest_t[b.parent.name].inverted() @ rest_t[n]).inverted() @ ((Mti @ pose_w[b.parent.name]).inverted() @ pose)
        else: basis = rest_t[n].inverted() @ pose
        pb = tgt.pose.bones[n]; pb.rotation_mode = 'QUATERNION'
        l, r, _ = basis.decompose(); pb.location = l; pb.rotation_quaternion = r
    bpy.context.view_layer.update()

def to_unity(a):  # (x, y, z) -> (-x, z, -y)
    return np.stack([-a[:, 0], a[:, 2], -a[:, 1]], -1)

frames = {k: [] for k in meshes}
table = {}
row = 0
for key, clip, n, loop, (w0, w1) in CLIPS:
    src = load_src(clip)
    act = src.animation_data.action
    f0, f1 = act.frame_range[0] + 1, act.frame_range[1]     # skip the T-pose reference frame
    a, b = f0 + (f1 - f0) * w0, f0 + (f1 - f0) * w1
    for i in range(n):
        t = (i / n) if loop else (i / max(1, n - 1))
        fr = a + (b - a) * t if n > 1 else a
        retarget(src, int(round(fr)))
        dg = bpy.context.evaluated_depsgraph_get()
        for name, m in meshes.items():
            ev = m.evaluated_get(dg); me = ev.to_mesh()
            co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co)
            no = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("normal", no)
            ev.to_mesh_clear()
            vi = layouts[name][0]
            frames[name].append((to_unity(co.reshape(-1, 3)[vi]), to_unity(no.reshape(-1, 3)[vi])))
    table[str(key)] = {"key": key, "clip": clip, "row": row, "frames": n, "loop": loop}
    row += n
    bpy.data.objects.remove(src, do_unlink=True)
    print("CLIP", key, clip, n)

for name, m in meshes.items():
    vi, uvs, tris = layouts[name]
    bind_pos = to_unity(np.array([m.data.vertices[i].co[:] for i in vi], np.float32))
    tris_u = tris[:, ::-1].copy()                      # handedness flip -> reverse winding
    F = len(frames[name]); V = len(vi)
    pos = np.zeros((F, V, 4), np.float16); nrm = np.zeros((F, V, 4), np.float16)
    for f, (p, nn) in enumerate(frames[name]):
        pos[f, :, :3] = p; pos[f, :, 3] = 1; nrm[f, :, :3] = nn
    with open(os.path.join(OUT, name + ".bytes"), "wb") as fh:
        fh.write(struct.pack("<4i", 0x56415431, V, tris_u.size, F))
        fh.write(bind_pos.astype("<f4").tobytes()); fh.write(uvs.astype("<f4").tobytes()); fh.write(tris_u.astype("<i4").tobytes())
        fh.write(pos.astype("<f2").tobytes()); fh.write(nrm.astype("<f2").tobytes())
    print("WROTE", name, V, "verts", F, "frames", os.path.getsize(os.path.join(OUT, name + ".bytes")), "bytes")
json.dump({"rows": row, "clips": list(table.values())}, open(os.path.join(OUT, "crowd_vat.json"), "w"), indent=1)
# preview: a few poses of the high mesh as a contact sheet (sanity check of the retargeting)
if len(argv) > 3:
    from PIL import Image, ImageDraw
    imgs = []
    for key, clip, n, loop, _ in CLIPS:
        r0 = table[str(key)]["row"]
        p = frames["CrowdHigh"][r0 + n // 2][0]
        im = Image.new("RGB", (160, 220), "white"); d = ImageDraw.Draw(im)
        xs, ys = p[:, 2] * -60 + 80, 200 - p[:, 1] * 95          # side view: Unity z -> screen x
        for x, y in zip(xs, ys): d.point((float(x), float(y)), fill=(30, 40, 50))
        d.text((4, 4), clip, fill=(200, 0, 0)); imgs.append(im)
    sheet = Image.new("RGB", (160 * len(imgs), 220), "white")
    for i, im in enumerate(imgs): sheet.paste(im, (i * 160, 0))
    sheet.save(argv[3])
