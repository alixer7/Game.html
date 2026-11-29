"""Plays an exported Biped-skeleton clip (Rocketbox source) on an exported soldier model and renders a contact sheet.
blender -b -noaudio --python anim_on_soldier.py -- <soldier.fbx> <basecolor.jpg> <clip.fbx> <out.png> [frames]"""
import bpy, sys, math
argv = sys.argv[sys.argv.index("--") + 1:]
sold, tex, clip, out = argv[:4]; nfr = int(argv[4]) if len(argv) > 4 else 5
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=clip)
src = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); act = src.animation_data.action
src.name = "SRC"
bpy.ops.import_scene.fbx(filepath=sold)
dst = next(o for o in bpy.data.objects if o.type == 'ARMATURE' and o.name != "SRC")
for o in bpy.data.objects:
    if o.type == 'MESH' and "LOD0" not in o.name: o.hide_render = True
img = bpy.data.images.load(tex)
for o in bpy.data.objects:
    if o.type == 'MESH':
        for s in o.material_slots:
            nt = s.material.node_tree; ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = img
            nt.links.new(ti.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
src.hide_render = True
# drive the soldier's bones from the clip with Copy Transforms in local space (identical rest conventions)
for pb in dst.pose.bones:
    if pb.name in src.pose.bones:
        c = pb.constraints.new('COPY_ROTATION'); c.target = src; c.subtarget = pb.name
        c.owner_space = 'LOCAL'; c.target_space = 'LOCAL'
        if pb.parent is None:
            c2 = pb.constraints.new('COPY_LOCATION'); c2.target = src; c2.subtarget = pb.name; c2.owner_space = 'LOCAL'; c2.target_space = 'LOCAL'
scn = bpy.context.scene
scn.render.engine = 'CYCLES'; scn.cycles.samples = 12; scn.cycles.use_denoising = False
scn.render.resolution_x, scn.render.resolution_y = 260, 340
w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.6, 0.65, 0.72, 1)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3; sun.rotation_euler = (0.8, 0, 0.6); scn.collection.objects.link(sun)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.4
from PIL import Image
f0, f1 = act.frame_range; tiles = []
for k in range(nfr):
    fr = int(f0 + (f1 - f0) * k / max(1, nfr - 1)); scn.frame_set(fr)
    hips = dst.matrix_world @ dst.pose.bones["Bip01 Pelvis"].head
    cam.location = (hips.x + 2.6, hips.y - 2.6, 1.0); cam.rotation_euler = (math.radians(88), 0, math.radians(45))
    p = out.replace(".png", f"_{k}.png"); scn.render.filepath = p; bpy.ops.render.render(write_still=True); tiles.append(p)
sheet = Image.new("RGB", (260 * nfr, 340), "white")
for k, p in enumerate(tiles): sheet.paste(Image.open(p).convert("RGB"), (k * 260, 0))
sheet.save(out)
