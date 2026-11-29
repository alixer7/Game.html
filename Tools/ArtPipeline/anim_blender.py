"""
Converts motion-capture clips to Unity-Humanoid-ready FBX animation files (Blender 4.x, background).

  blender -b -noaudio --python anim_blender.py -- <src.fbx|src.bvh> <out.fbx> <ClipName> [--start S] [--end E]
          [--loop MINLEN MAXLEN] [--scan] [--stick preview.png]

Sources
  * Microsoft Rocketbox mocap (3ds Max Biped, 30 fps, MIT): facial/helper bones dropped, Biped hierarchy fixed
    (thighs -> pelvis, clavicles -> spine2) exactly like the soldier models.
  * CMU Graphics Lab mocap, cgspeed "MotionBuilder-friendly" BVH (120 fps, inches): resampled to 30 fps, metres.
For both, the motion is recorded in WORLD space, the rest pose is rebuilt as a clean T-pose (legs straight, arms
horizontal) and the motion is re-applied on top. Unity's Humanoid importer therefore builds a correct avatar from
every file and retargets all clips onto the soldiers through muscle space with no pose offsets.
--start/--end are SOURCE frames (CMU: 120 fps numbering). --loop finds the best seamless cycle inside the range.
"""
import bpy, sys, os, math
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT, CLIP = argv[0], argv[1], argv[2]
def opt(name, n=1, cast=float):
    if name not in argv: return None
    i = argv.index(name); v = [cast(x) for x in argv[i + 1:i + 1 + n]]
    return v if n > 1 else v[0]
START, END = opt("--start"), opt("--end")
LOOP = opt("--loop", 2)
SCAN = "--scan" in argv
STICK = opt("--stick", 1, str)
IS_BVH = SRC.lower().endswith(".bvh")
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene
scn.render.fps = FPS
if IS_BVH:
    bpy.ops.import_anim.bvh(filepath=SRC, global_scale=0.0564, use_fps_scale=True, update_scene_fps=False,
                            frame_start=1, rotate_mode='NATIVE', axis_forward='-Z', axis_up='Y')
    to_out = lambda f: (f - 1) * FPS / 120.0 + 1
else:
    bpy.ops.import_scene.fbx(filepath=SRC, automatic_bone_orientation=False, ignore_leaf_bones=False)
    to_out = lambda f: f
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
for o in list(bpy.data.objects):
    if o.type != 'ARMATURE': bpy.data.objects.remove(o, do_unlink=True)
act = arm.animation_data.action
f0, f1 = int(math.ceil(act.frame_range[0])), int(math.floor(act.frame_range[1]))
a = max(f0, int(round(to_out(START)))) if START is not None else f0
b = min(f1, int(round(to_out(END)))) if END is not None else f1

if IS_BVH:
    N = dict(hips="Hips", spine="Spine1", lthigh="LeftUpLeg", lcalf="LeftLeg", lfoot="LeftFoot",
             lclav="LeftShoulder", luarm="LeftArm", lfarm="LeftForeArm", lhand="LeftHand", lfing="LeftFingerBase")
else:
    N = dict(hips="Bip01 Pelvis", spine="Bip01 Spine2", lthigh="Bip01 L Thigh", lcalf="Bip01 L Calf", lfoot="Bip01 L Foot",
             lclav="Bip01 L Clavicle", luarm="Bip01 L UpperArm", lfarm="Bip01 L Forearm", lhand="Bip01 L Hand", lfing="Bip01 L Finger2")
def side(name, s):
    if IS_BVH: return name.replace("Left", "Right") if s == "R" else name
    return name.replace(" L ", " R ") if s == "R" else name

# ------------------------------------------------------------------ record world-space motion
pbs = arm.pose.bones
KEEP = None
if not IS_BVH:
    head = arm.data.bones["Bip01 Head"]
    drop = {bb.name for bb in head.children_recursive if bb.name not in ("Bip01 LEye", "Bip01 REye")}
    KEEP = [bb.name for bb in arm.data.bones if bb.name not in drop and bb.name.startswith("Bip01 ")
            and "Footsteps" not in bb.name and "Ponytail" not in bb.name and "Prop" not in bb.name]
names = KEEP if KEEP else [bb.name for bb in arm.data.bones]
rec = {}
for f in range(a, b + 1):
    scn.frame_set(f)
    mw = arm.matrix_world
    rec[f] = {}
    for n in names:
        m = mw @ pbs[n].matrix
        loc, rot, _ = m.decompose()
        rec[f][n] = (loc.copy(), rot.copy())

def features(f):
    hl, hr = rec[f][N["hips"]]
    inv = hr.inverted()
    feat = [hl.z]
    for key in ("lthigh", "lcalf", "lfoot", "luarm", "lfarm", "spine"):
        for s in ("L", "R"):
            n = side(N[key], s)
            if n in rec[f]: feat.append(inv @ rec[f][n][1])
    return feat

def pose_dist(f, g):
    fa, fb = features(f), features(g)
    d = abs(fa[0] - fb[0]) * 4.0
    for qa, qb in zip(fa[1:], fb[1:]): d += qa.rotation_difference(qb).angle
    return d

if SCAN:
    for f in range(a, b + 1, 6):
        hl, hr = rec[f][N["hips"]]
        yaw = math.degrees(hr.to_euler().z)
        print(f"SCAN f={f} src={int((f-1)*4+1) if IS_BVH else f} hips=({hl.x:.2f},{hl.y:.2f},{hl.z:.2f}) yaw={yaw:.0f}")
    sys.exit(0)

if LOOP:
    mn, mx = int(LOOP[0]), int(LOOP[1])
    best = (1e9, a, a + mn)
    for i in range(a, max(a + 1, b - mn + 1)):
        for j in range(i + mn, min(b, i + mx) + 1):
            d = pose_dist(i, j)
            if d < best[0]: best = (d, i, j)
    _, a, b = best
    print(f"LOOP best {a}..{b} ({b - a} frames) dist={best[0]:.3f}")

# ------------------------------------------------------------------ face forward (-Y) + measure ground speed
# facing from the hip left-right axis (works standing, crouched, prone and lying): F = L x up
import json
lthigh, rthigh = side(N["lthigh"], "L"), side(N["lthigh"], "R")
def facing(f):
    L = rec[f][lthigh][0] - rec[f][rthigh][0]; L.z = 0
    if L.length < 1e-4: return Vector((0, -1, 0))
    F = L.normalized().cross(Vector((0, 0, 1))); return F.normalized()
acc = Vector((0, 0, 0))
for f in range(a, b + 1): acc += facing(f)
if acc.length > 1e-4:
    ang = math.atan2(acc.y, acc.x) - math.atan2(-1.0, 0.0)          # rotate mean facing onto -Y
    R = Matrix.Rotation(-ang, 4, 'Z')
    pivot = rec[a][N["hips"]][0].copy(); pivot.z = 0
    Rq = R.to_quaternion()
    for f in range(a, b + 1):
        for n in rec[f]:
            loc, rot = rec[f][n]
            rec[f][n] = (pivot + R @ (loc - pivot), Rq @ rot)
h0, h1 = rec[a][N["hips"]][0], rec[b][N["hips"]][0]
dist = math.hypot(h1.x - h0.x, h1.y - h0.y)
dur = max(1e-3, (b - a) / FPS)
meta = {"clip": CLIP, "frames": b - a + 1, "seconds": round(dur, 3), "speed": round(dist / dur, 3),
        "loop": bool(LOOP), "source": os.path.basename(SRC)}
os.makedirs(os.path.dirname(OUT), exist_ok=True)
json.dump(meta, open(OUT[:-4] + ".json", "w"), indent=1)
print(f"META speed={meta['speed']} m/s")

# ------------------------------------------------------------------ rebuild the rest pose
arm.animation_data.action = None
for pb in pbs:
    pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
if KEEP:
    for bb in list(eb):
        if bb.name not in KEEP: eb.remove(bb)
    for s in ("L", "R"):
        eb[f"Bip01 {s} Thigh"].use_connect = False; eb[f"Bip01 {s} Thigh"].parent = eb["Bip01 Pelvis"]
        eb[f"Bip01 {s} Clavicle"].use_connect = False; eb[f"Bip01 {s} Clavicle"].parent = eb["Bip01 Spine2"]
bpy.ops.object.mode_set(mode='POSE')
bpy.context.view_layer.update()
pbs = arm.pose.bones   # edit mode rebuilt the pose: never reuse the old pose-bone references
def align(bone, child, target):
    if bone not in pbs or child not in pbs: return
    pb, cb = pbs[bone], pbs[child]
    cur = cb.head - pb.head
    if cur.length < 1e-6: return
    rot = cur.normalized().rotation_difference(Vector(target).normalized())
    T = Matrix.Translation(pb.head)
    pb.matrix = T @ rot.to_matrix().to_4x4() @ T.inverted() @ pb.matrix
    bpy.context.view_layer.update()
for s, x in (("L", 1.0), ("R", -1.0)):
    align(side(N["lthigh"], s), side(N["lcalf"], s), (0, 0, -1))
    align(side(N["lcalf"], s), side(N["lfoot"], s), (0, 0, -1))
    align(side(N["lclav"], s), side(N["luarm"], s), (x, 0.0, -0.08))
    align(side(N["luarm"], s), side(N["lfarm"], s), (x, 0, 0))
    align(side(N["lfarm"], s), side(N["lhand"], s), (x, 0, 0))
    align(side(N["lhand"], s), side(N["lfing"], s), (x, 0, 0))
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode='OBJECT')
# ground the T-pose: Unity builds each clip's Humanoid avatar from the frame-0 T-pose, so it must stand on the floor
# like the soldiers' own T-pose (ankles at the clip's lowest ankle height, clamped to 6-11 cm). BVH rests put the
# hips at the origin and some Rocketbox rests are crouched: without this the reference feet sat 0.4-1.0 m below
# ground. Moves the whole rest skeleton; the motion below is keyed absolutely against the rest, so it is unchanged.
feet = [side(N["lfoot"], s) for s in ("L", "R")]
ank = min(max(min(rec[f][ft][0].z for f in range(a, b + 1) for ft in feet), 0.06), 0.11)
dz = ank - min(arm.data.bones[ft].head_local.z for ft in feet)
if abs(dz) > 1e-4:   # rigid shift via the object (editing connected bones' heads would also drag parent tails)
    arm.location.z += dz
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)

# ------------------------------------------------------------------ re-apply the motion on the T-pose rest
pbs = arm.pose.bones
newact = bpy.data.actions.new(CLIP)
arm.animation_data_create(); arm.animation_data.action = newact
order = []
def walk(bone):
    order.append(bone.name)
    for c in bone.children: walk(c)
for root in [bb for bb in arm.data.bones if bb.parent is None]: walk(root)
rest = {bb.name: bb.matrix_local.copy() for bb in arm.data.bones}
for k, f in enumerate(range(a, b + 1)):
    pose = {}
    for n in order:
        loc, rot = rec[f][n]
        pose[n] = Matrix.LocRotScale(loc, rot, Vector((1, 1, 1)))
    for n in order:
        bone = arm.data.bones[n]
        if bone.parent:
            pn = bone.parent.name
            basis = (rest[pn].inverted() @ rest[n]).inverted() @ (pose[pn].inverted() @ pose[n])
        else:
            basis = rest[n].inverted() @ pose[n]
        pb = pbs[n]
        pb.rotation_mode = 'QUATERNION'
        l, r, _ = basis.decompose()
        pb.location = l; pb.rotation_quaternion = r
        fr = k + 1
        pb.keyframe_insert("rotation_quaternion", frame=fr)
        if bone.parent is None or IS_BVH or n == "Bip01 Pelvis": pb.keyframe_insert("location", frame=fr)
# frame 0 = the T-pose rest (identity basis). An armature-only FBX has no bind pose, so Blender writes each node's
# default transform from the CURRENT frame and Unity builds the Humanoid avatar from those defaults: exporting from
# frame 0 makes that default the T-pose. Unity clip ranges start at frame 1 (see SoldierAnimationImport).
for n in order:
    pb = pbs[n]; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0)
    pb.keyframe_insert("rotation_quaternion", frame=0)
    if arm.data.bones[n].parent is None or IS_BVH or n == "Bip01 Pelvis": pb.keyframe_insert("location", frame=0)
scn.frame_start, scn.frame_end = 0, b - a + 1
scn.frame_set(0)
print(f"CLIP {CLIP} frames={b - a + 1} ({(b - a) / FPS:.2f}s) src_out_range={a}..{b} bones={len(arm.data.bones)} tpose_ground_dz={dz:+.3f}")

if STICK:
    # stick-figure check render of a few frames (capsule per bone, rigidly skinned)
    arm.data.pose_position = 'REST'; bpy.context.view_layer.update()
    sticks = []
    for bb in arm.data.bones:
        ln = (bb.tail_local - bb.head_local).length
        child_heads = [c.head_local for c in bb.children]
        if child_heads: ln = max(ln, max((c - bb.head_local).length for c in child_heads)); tail = max(child_heads, key=lambda c: (c - bb.head_local).length)
        else: tail = bb.tail_local
        if ln < 0.02: continue
        bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.03, depth=ln)
        st = bpy.context.object; st.name = "Stick"
        d = (tail - bb.head_local).normalized()
        st.matrix_world = Matrix.Translation((bb.head_local + tail) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        mw = st.matrix_world.copy()
        st.parent = arm; st.parent_type = 'BONE'; st.parent_bone = bb.name; st.matrix_world = mw
        sticks.append(st)
    arm.data.pose_position = 'POSE'; bpy.context.view_layer.update()
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 4; scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 320, 320
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (1, 1, 1, 1)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
    import numpy as np
    frames = [1 + int(i * (b - a) / 3) for i in range(4)]
    tiles = []
    for fr in frames:
        scn.frame_set(fr)
        hp = arm.matrix_world @ pbs[order[0]].head
        cam.location = (hp.x + 3.2, hp.y - 3.2, 0.9); cam.rotation_euler = (math.radians(90), 0, math.radians(45))
        p = STICK.replace(".png", f"_{fr}.png"); scn.render.filepath = p; bpy.ops.render.render(write_still=True); tiles.append(p)
    print("STICK", tiles)
    scn.frame_set(0)

for o in bpy.context.view_layer.objects: o.select_set(False)
arm.select_set(True); bpy.context.view_layer.objects.active = arm
for o in list(bpy.data.objects):
    if o.name == "Stick": bpy.data.objects.remove(o, do_unlink=True)
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL',
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                         bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
                         bake_anim_simplify_factor=0.5, armature_nodetype='NULL')
print("EXPORTED", OUT)
