"""
Authors the military low crawl (A_ProneCrawl) procedurally on top of the CMU face-down pose (A_ProneIdle):
alternating knee draw along the ground (thigh abduction/flexion + knee flexion in the ground plane), opposite
elbow pull, spine/pelvis sway. In place (Unity removes root motion), 30 fps, T-pose at frame 0 like every clip.
blender -b -noaudio --python prone_crawl.py -- <A_ProneIdle.fbx> <out A_ProneCrawl.fbx> [cycle_frames=44]
"""
import bpy, sys, math
from mathutils import Matrix, Vector
argv = sys.argv[sys.argv.index("--") + 1:]
src, out = argv[0], argv[1]; N = int(argv[2]) if len(argv) > 2 else 44
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = 30
bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
scn = bpy.context.scene
scn.frame_set(20)                                   # settled face-down pose (frame 1 of the import is the T-pose)
pbs = arm.pose.bones
base = {pb.name: pb.matrix.copy() for pb in pbs}    # armature-space pose
arm.animation_data.action = None
order = []
def walk(b):
    order.append(b.name)
    for c in b.children: walk(c)
for r in [b for b in arm.data.bones if b.parent is None]: walk(r)
rest = {b.name: b.matrix_local.copy() for b in arm.data.bones}
act = bpy.data.actions.new("A_ProneCrawl"); arm.animation_data.action = act
Z = Vector((0, 0, 1))
def key(frame, pose):
    for n in order:
        b = arm.data.bones[n]
        if b.parent: basis = (rest[b.parent.name].inverted() @ rest[n]).inverted() @ (pose[b.parent.name].inverted() @ pose[n])
        else: basis = rest[n].inverted() @ pose[n]
        l, r, _ = basis.decompose()
        pb = pbs[n]; pb.rotation_mode = 'QUATERNION'; pb.location = l; pb.rotation_quaternion = r
        pb.keyframe_insert("rotation_quaternion", frame=frame); pb.keyframe_insert("location", frame=frame)

def rotate_subtree(pose, name, axis, deg):
    """rotate bone `name` and all its descendants about the bone head (armature space)."""
    pivot = pose[name].to_translation()
    R = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-pivot)
    stack = [arm.data.bones[name]]
    while stack:
        b = stack.pop(); pose[b.name] = R @ pose[b.name]; stack.extend(b.children)

# the body's long axis in the ground plane (hips -> head) for the roll sway
hips_p = base["Hips"].to_translation(); head_p = base["Head"].to_translation()
along = (head_p - hips_p); along.z = 0; along.normalize()
# which side is the soldier's left in this lying pose (LeftUpLeg relative to the long axis)
side = (base["LeftUpLeg"].to_translation() - hips_p)
lsign = 1.0 if along.cross(Z).dot(side) < 0 else -1.0
for f in range(1, N + 2):
    ph = 2 * math.pi * (f - 1) / N
    L, R = max(0.0, math.sin(ph)), max(0.0, -math.sin(ph))
    s = math.sin(ph)
    pose = {k: v.copy() for k, v in base.items()}
    rotate_subtree(pose, "Hips", along, 6 * s)                       # pelvis roll toward the drawn-up knee
    rotate_subtree(pose, "Spine1", Z, -7 * s * lsign)                 # lateral spine bend
    rotate_subtree(pose, "LeftUpLeg", Z, -42 * L * lsign)             # knee drawn up along the ground
    rotate_subtree(pose, "LeftLeg", Z, 85 * L * lsign)                # calf folds back
    rotate_subtree(pose, "RightUpLeg", Z, 42 * R * lsign)
    rotate_subtree(pose, "RightLeg", Z, -85 * R * lsign)
    rotate_subtree(pose, "LeftArm", Z, -14 * R * lsign + 6 * L * lsign)   # opposite elbow reaches forward
    rotate_subtree(pose, "RightArm", Z, 14 * L * lsign - 6 * R * lsign)
    rotate_subtree(pose, "Neck", along, -3 * s)
    key(f, pose)
for n in order:   # T-pose frame 0 (see anim_blender.py)
    pb = pbs[n]; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0)
    pb.keyframe_insert("rotation_quaternion", frame=0); pb.keyframe_insert("location", frame=0)
scn.frame_start, scn.frame_end = 0, N + 1
scn.frame_set(0)
for o in bpy.context.view_layer.objects: o.select_set(False)
arm.select_set(True); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL',
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                         bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
                         bake_anim_simplify_factor=0.5, armature_nodetype='NULL')
import json
json.dump({"clip": "A_ProneCrawl", "frames": N + 1, "seconds": round(N / 30.0, 3), "speed": 0.45, "loop": True,
           "source": "procedural on CMU 140_01"}, open(out[:-4] + ".json", "w"), indent=1)
print("CRAWL", out, N + 1, "frames lsign", lsign)
