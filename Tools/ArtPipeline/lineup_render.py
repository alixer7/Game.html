"""Offline preview (Blender Cycles, NOT in-engine): soldiers of both teams in a line, posed with a mocap frame.
blender -b -noaudio --python lineup_render.py -- <art_root> <clip.fbx> <out.png>"""
import bpy, sys, os, math
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
ART, CLIP, OUT = argv
bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=CLIP)
src = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); src.name = "SRC"; src.hide_render = True
avatars = ["Military_Male_01", "Military_Male_03", "Military_Female_01", "Military_Male_04", "Military_Male_02", "Military_Male_05", "Military_Female_02", "Military_Male_06"]
x = 0.0
for k, av in enumerate(avatars):
    team = "Blue" if k % 2 == 0 else "Red"
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(ART, "Characters/Soldiers", av, av + ".fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == 'ARMATURE')
    arm.location.x = x; arm.rotation_euler.z = math.radians(15 if k % 2 else -15)
    tex = bpy.data.images.load(os.path.join(ART, "Characters/Soldiers", av, "Textures", f"T_{av}_BaseColor_{team}.jpg"))
    for o in new:
        if o.type != 'MESH': continue
        if "LOD0" not in o.name: o.hide_render = True; continue
        for s in o.material_slots:
            m = s.material.copy(); s.material = m; m.use_nodes = True; nt = m.node_tree
            ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = tex
            nt.links.new(ti.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
            nt.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.75
    for pb in arm.pose.bones:
        if pb.name in src.pose.bones:
            c = pb.constraints.new('COPY_ROTATION'); c.target = src; c.subtarget = pb.name; c.owner_space = 'LOCAL'; c.target_space = 'LOCAL'
    x += 0.95
scn.frame_set(40)
scn.render.engine = 'CYCLES'; scn.cycles.samples = 32; scn.cycles.use_denoising = False
scn.render.resolution_x, scn.render.resolution_y = 1600, 620
w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True
hdr = os.path.join(ART, "Sky", "belfast_open_field_2k.hdr")
if os.path.exists(hdr):
    env = w.node_tree.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(hdr)
    w.node_tree.links.new(env.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 2.5; sun.rotation_euler = (0.9, 0.15, 0.7); scn.collection.objects.link(sun)
bpy.ops.mesh.primitive_plane_add(size=60, location=(x / 2, 0, 0)); g = bpy.context.object
gm = bpy.data.materials.new("G"); gm.use_nodes = True
gt = os.path.join(ART, "Environment/Textures/Ground_Dirt/T_Ground_Dirt_BaseColor.jpg")
if os.path.exists(gt):
    ti = gm.node_tree.nodes.new("ShaderNodeTexImage"); ti.image = bpy.data.images.load(gt)
    mp = gm.node_tree.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (20, 20, 1)
    tc = gm.node_tree.nodes.new("ShaderNodeTexCoord")
    gm.node_tree.links.new(tc.outputs["UV"], mp.inputs["Vector"]); gm.node_tree.links.new(mp.outputs["Vector"], ti.inputs["Vector"])
    gm.node_tree.links.new(ti.outputs["Color"], gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
g.data.materials.append(gm)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
cam.data.lens = 40
cx = (x - 0.95) / 2
cam.location = (cx, -9.5, 1.5); cam.rotation_euler = (Vector((cx, 0, 0.95)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scn.render.filepath = OUT; bpy.ops.render.render(write_still=True)
