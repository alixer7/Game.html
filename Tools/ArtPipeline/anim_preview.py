"""Renders a contact sheet of an exported animation FBX (stick figure) - validates the file Unity will import.
blender -b -noaudio --python anim_preview.py -- <clip.fbx> <out.png> [frames=6] [top]"""
import bpy, sys, math
from mathutils import Matrix
argv = sys.argv[sys.argv.index("--") + 1:]
src, out = argv[0], argv[1]; nfr = int(argv[2]) if len(argv) > 2 else 6
TOP = len(argv) > 3 and argv[3] == "top"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
scn = bpy.context.scene
act = arm.animation_data.action; f0, f1 = act.frame_range
mat = bpy.data.materials.new("Dark"); mat.diffuse_color = (0.08, 0.1, 0.12, 1); mat.use_nodes = True
mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.05, 0.07, 0.09, 1)
arm.data.pose_position = 'REST'; bpy.context.view_layer.update()
for bb in arm.data.bones:
    kids = [c.head_local for c in bb.children]
    tail = max(kids, key=lambda c: (c - bb.head_local).length) if kids else bb.tail_local
    ln = (tail - bb.head_local).length
    if ln < 0.02 or ln > 0.8: continue
    bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.025, depth=ln)
    st = bpy.context.object; st.data.materials.append(mat)
    d = (tail - bb.head_local).normalized()
    st.matrix_world = Matrix.Translation((bb.head_local + tail) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    mw = st.matrix_world.copy(); st.parent = arm; st.parent_type = 'BONE'; st.parent_bone = bb.name; st.matrix_world = mw
arm.data.pose_position = 'POSE'
bpy.ops.mesh.primitive_plane_add(size=6); g = bpy.context.object
gm = bpy.data.materials.new("G"); gm.use_nodes = True; gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.6, 0.6, 0.55, 1); g.data.materials.append(gm)
scn.render.engine = 'CYCLES'; scn.cycles.samples = 8; scn.cycles.use_denoising = False
scn.render.resolution_x, scn.render.resolution_y = 260, 300
w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.85, 0.9, 1, 1)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3; sun.rotation_euler = (0.8, 0, 0.6); scn.collection.objects.link(sun)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.6
tiles = []
from PIL import Image
for k in range(nfr):
    fr = int(f0 + (f1 - f0) * k / max(1, nfr - 1)); scn.frame_set(fr)
    hips = arm.matrix_world @ arm.pose.bones[0].head
    g.location = (hips.x, hips.y, 0)
    if TOP: cam.location = (hips.x, hips.y, 4.0); cam.rotation_euler = (0, 0, 0)
    else: cam.location = (hips.x + 3.0, hips.y - 3.0, 1.0); cam.rotation_euler = (math.radians(88), 0, math.radians(45))
    p = out.replace(".png", f"_{k}.png"); scn.render.filepath = p; bpy.ops.render.render(write_still=True); tiles.append(p)
sheet = Image.new("RGB", (260 * nfr, 300), "white")
for k, p in enumerate(tiles): sheet.paste(Image.open(p).convert("RGB"), (k * 260, 0))
sheet.save(out)
