# Renders contact sheets of retargeted clips for visual checking (Cycles CPU).
#   python tools/blender/preview_poses.py -- <debug.blend> <out_dir> <clip>[,<clip>...] [n_frames] [view]
import bpy, sys, os, math
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:]
BLEND, OUTDIR, CLIPS = ARGS[0], ARGS[1], ARGS[2].split(',')
NF = int(ARGS[3]) if len(ARGS) > 3 else 6
VIEW = ARGS[4] if len(ARGS) > 4 else 'side'
TEX = '/home/user/assets_src/rocketbox/Assets/Avatars/Professions'
os.makedirs(OUTDIR, exist_ok=True)

bpy.ops.wm.open_mainfile(filepath=BLEND)
sc = bpy.context.scene
arm = bpy.data.objects['Armature']


def mat_from(name, path):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    bsdf = nt.nodes.get('Principled BSDF')
    if path and os.path.exists(path):
        img = bpy.data.images.load(path)
        tn = nt.nodes.new('ShaderNodeTexImage')
        tn.image = img
        nt.links.new(tn.outputs['Color'], bsdf.inputs['Base Color'])
        if 'opacity' in path:
            nt.links.new(tn.outputs['Alpha'], bsdf.inputs['Alpha'])
    bsdf.inputs['Roughness'].default_value = 0.7
    return m


mats = {
    'Body': mat_from('pv_body', TEX + '/Sports_Male_02/Textures/m301_body_color.tga'),
    'Head_A': mat_from('pv_head_a', TEX + '/Sports_Male_02/Textures/m301_head_color.tga'),
    'Head_B': mat_from('pv_head_b', TEX + '/Sports_Male_03/Textures/m300_head_color.tga'),
    'Hair_B': mat_from('pv_hair_b', TEX + '/Sports_Male_03/Textures/m300_opacity_color.tga'),
}
for o in bpy.data.objects:
    if o.type == 'MESH':
        o.data.materials.clear()
        o.data.materials.append(mats.get(o.name, mats['Body']))
        o.hide_render = o.name in ('Head_B', 'Hair_B')

# ground, light, camera
bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
g = bpy.context.object
gm = bpy.data.materials.new('ground')
gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.12, 0.3, 0.1, 1)
g.data.materials.append(gm)
# ball marker
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.11, location=(0, 0, -5))
ball = bpy.context.object
bm = bpy.data.materials.new('ball')
bm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.9, 0.9, 0.9, 1)
ball.data.materials.append(bm)
bpy.ops.object.light_add(type='SUN', location=(0, 0, 10))
sun = bpy.context.object
sun.data.energy = 4
sun.rotation_euler = (math.radians(40), 0, math.radians(30))
world = bpy.data.worlds.new('w') if not sc.world else sc.world
sc.world = world
world.color = (0.5, 0.55, 0.6)
bpy.ops.object.camera_add()
cam = bpy.context.object
sc.camera = cam
cam.data.lens = 50
sc.render.engine = 'CYCLES'
sc.cycles.samples = 12
sc.cycles.use_denoising = False
sc.render.resolution_x = 360
sc.render.resolution_y = 480
sc.render.film_transparent = False

import json
meta = {}
mp = os.path.join(os.path.dirname(BLEND), 'anim_meta.json')
if os.path.exists(mp):
    meta = json.load(open(mp))

for clip in CLIPS:
    act = bpy.data.actions.get(clip)
    if act is None:
        print('no action', clip)
        continue
    arm.animation_data.action = act
    try:
        arm.animation_data.action_slot = act.slots[0]
    except Exception:
        pass
    f0, f1 = act.frame_range
    info = meta.get(clip, {})
    ct = info.get('contact_time')
    times = [f0 + (f1 - f0) * i / (NF - 1) for i in range(NF)]
    if ct is not None:
        cf = 1 + ct * sc.render.fps
        # replace the closest sample with the contact frame
        j = min(range(NF), key=lambda i: abs(times[i] - cf))
        times[j] = cf
    files = []
    for i, fr in enumerate(times):
        sc.frame_set(int(fr), subframe=fr - int(fr))
        root = arm.matrix_world @ arm.pose.bones['Root'].matrix
        rp = root.translation
        # camera looks at the character from its side (or front)
        tgt = Vector((rp.x, rp.y, 0.9))
        if VIEW == 'side':
            cam.location = tgt + Vector((5.5, 0, 0.6))
        elif VIEW == 'front':
            cam.location = tgt + Vector((0, -5.5, 0.6))
        else:
            cam.location = tgt + Vector((3.9, -3.9, 1.2))
        d = tgt - cam.location
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        # ball at contact position (Godot model space -> Blender: x, -z, y), relative to the clip origin
        if ct is not None and abs(fr - (1 + ct * sc.render.fps)) < 0.01:
            cp = info['contact_pos']
            ball.location = (cp[0], -cp[2], cp[1])
        else:
            ball.location = (0, 0, -5)
        sc.render.filepath = os.path.join(OUTDIR, '%s_%02d.png' % (clip, i))
        bpy.ops.render.render(write_still=True)
        files.append(sc.render.filepath)
    print('SHEET', clip, ' '.join(files))
