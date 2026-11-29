"""Offline check (Blender Cycles, NOT Unity): plays an exported clip of EITHER skeleton (Rocketbox Biped or CMU) on an
exported soldier by retargeting world-space rotations relative to the T-pose at frame 0 - the same reference Unity's
Humanoid retargeting uses - and renders a contact sheet. Validates the CMU-sourced clips on a real body.
blender -b -noaudio --python anim_retarget_preview.py -- <soldier.fbx> <basecolor.jpg> <out.png> <clip.fbx> [<clip.fbx> ...]"""
import bpy, sys, math, os
from mathutils import Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
SOLD, TEX, OUT = argv[:3]; CLIPS = argv[3:]
NFR = 5
CMU = {
    "Hips": "Pelvis", "LowerBack": "Spine", "Spine": "Spine1", "Spine1": "Spine2", "Neck": "Neck", "Head": "Head",
    "LeftShoulder": "L Clavicle", "LeftArm": "L UpperArm", "LeftForeArm": "L Forearm", "LeftHand": "L Hand",
    "RightShoulder": "R Clavicle", "RightArm": "R UpperArm", "RightForeArm": "R Forearm", "RightHand": "R Hand",
    "LeftUpLeg": "L Thigh", "LeftLeg": "L Calf", "LeftFoot": "L Foot", "LeftToeBase": "L Toe0",
    "RightUpLeg": "R Thigh", "RightLeg": "R Calf", "RightFoot": "R Foot", "RightToeBase": "R Toe0",
}


def depth(b):
    d = 0
    while b.parent: b = b.parent; d += 1
    return d


def world_rot(arm, pb): return (arm.matrix_world @ pb.matrix).to_quaternion()


def world_pos(arm, pb): return arm.matrix_world @ pb.head


def leg_len(arm, thigh, foot):
    return (world_pos(arm, arm.pose.bones[thigh]) - world_pos(arm, arm.pose.bones[foot])).length


from PIL import Image, ImageDraw
rows = []
for clip in CLIPS:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=clip)
    src = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); src.name = "SRC"; src.hide_render = True
    act = src.animation_data.action
    bpy.ops.import_scene.fbx(filepath=SOLD)
    dst = next(o for o in bpy.data.objects if o.type == 'ARMATURE' and o.name != "SRC")
    img = bpy.data.images.load(TEX)
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        if "LOD0" not in o.name: o.hide_render = True; continue
        for s in o.material_slots:
            nt = s.material.node_tree; ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = img
            nt.links.new(ti.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    biped = "Bip01 Pelvis" in src.pose.bones
    pairs = [(n, n) for n in src.pose.bones.keys() if n in dst.pose.bones] if biped else \
            [(s, "Bip01 " + d) for s, d in CMU.items() if s in src.pose.bones]
    pairs.sort(key=lambda p: depth(dst.pose.bones[p[1]]))
    scn = bpy.context.scene
    # references: clip at its frame-0 T-pose, soldier at its rest (= T-pose)
    scn.frame_set(0)
    s0 = {s: world_rot(src, src.pose.bones[s]) for s, _ in pairs}
    d0 = {d: world_rot(dst, dst.pose.bones[d]) for _, d in pairs}
    root_s, root_d = pairs[0]
    hip0_s, hip0_d = world_pos(src, src.pose.bones[root_s]), world_pos(dst, dst.pose.bones[root_d])
    if biped: ratio = 1.0
    else: ratio = leg_len(dst, "Bip01 L Thigh", "Bip01 L Foot") / leg_len(src, "LeftUpLeg", "LeftFoot")
    dobj = dst.matrix_world.to_quaternion(); dinv = dst.matrix_world.inverted()

    def pose(fr):
        scn.frame_set(fr)
        for pb in dst.pose.bones: pb.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()
        for s, d in pairs:
            q = world_rot(src, src.pose.bones[s]) @ s0[s].inverted() @ d0[d]
            pb = dst.pose.bones[d]
            head = dinv @ (hip0_d + (world_pos(src, src.pose.bones[s]) - hip0_s) * ratio) if d == root_d else pb.matrix.translation
            pb.matrix = Matrix.LocRotScale(head, dobj.inverted() @ q, (1, 1, 1))
            bpy.context.view_layer.update()

    scn.render.engine = 'CYCLES'; scn.cycles.samples = 12; scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 260, 340
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.6, 0.65, 0.72, 1)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3; sun.rotation_euler = (0.8, 0, 0.6); scn.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
    f0, f1 = act.frame_range; f0 += 1; tiles = []      # Blender imports FBX frame 0 (the T-pose) as frame 1: skip it
    for k in range(NFR):
        fr = int(round(f0 + (f1 - f0) * k / (NFR - 1))); pose(fr)
        hips = world_pos(dst, dst.pose.bones[root_d])
        cam.location = (hips.x + 2.6, hips.y - 2.6, 1.0); cam.rotation_euler = (math.radians(88), 0, math.radians(45))
        p = OUT.replace(".png", f"_tmp{k}.png"); scn.render.filepath = p; bpy.ops.render.render(write_still=True)
        tiles.append(Image.open(p).convert("RGB")); os.remove(p)
    rows.append((os.path.splitext(os.path.basename(clip))[0], tiles))

sheet = Image.new("RGB", (260 * NFR, 340 * len(rows)), "white"); dr = ImageDraw.Draw(sheet)
for r, (name, tiles) in enumerate(rows):
    for k, t in enumerate(tiles): sheet.paste(t, (k * 260, r * 340))
    dr.text((6, r * 340 + 4), name, fill=(170, 0, 0))
sheet.save(OUT)
print("SHEET", OUT, sheet.size)
