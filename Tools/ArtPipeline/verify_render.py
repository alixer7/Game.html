"""Round-trip check: re-import an exported soldier FBX, pose it (proves skinning survived), render LODs side by side.
blender -b -noaudio --python verify_render.py -- <soldier.fbx> <basecolor.jpg> <out.png> [lod index]"""
import bpy, sys, math
from mathutils import Euler
argv = sys.argv[sys.argv.index("--") + 1:]
fbx, tex, out = argv[0], argv[1], argv[2]
ONLY = int(argv[3]) if len(argv) > 3 else 0
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
img = bpy.data.images.load(tex)
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    for slot in o.material_slots:
        m = slot.material; m.use_nodes = True; nt = m.node_tree
        ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = img
        nt.links.new(ti.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    n = o.name
    if "LOD" in n:
        i = int(n[-1]); o.hide_render = (i != ONLY)
    print("MESH", n, len(o.data.vertices), [md.type for md in o.modifiers])
# a rifle-ready-ish pose: arms down/forward, knee bend -> proves the skin follows the bones
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='POSE')
pb = arm.pose.bones
def rot(name, x=0, y=0, z=0):
    b = pb[name]; b.rotation_mode = 'XYZ'; b.rotation_euler = Euler((math.radians(x), math.radians(y), math.radians(z)))
for s in ("L", "R"):
    rot(f"Bip01 {s} UpperArm", 0, 0, 0)
print("POSE axes sample", pb["Bip01 L UpperArm"].matrix)
# rotate in world space instead (robust to bone roll)
import mathutils
def wrot(name, axis, deg):
    b = pb[name]; M = b.matrix.copy(); T = mathutils.Matrix.Translation(b.head)
    b.matrix = T @ mathutils.Matrix.Rotation(math.radians(deg), 4, axis) @ T.inverted() @ M
    bpy.context.view_layer.update()
wrot("Bip01 L UpperArm", 'Y', 60); wrot("Bip01 R UpperArm", 'Y', -60)
wrot("Bip01 L Forearm", 'Z', 70); wrot("Bip01 R Forearm", 'Z', -70)
wrot("Bip01 L Thigh", 'X', 25); wrot("Bip01 L Calf", 'X', -40)
bpy.ops.object.mode_set(mode='OBJECT')
scn = bpy.context.scene
scn.render.engine = 'CYCLES'; scn.cycles.samples = 16; scn.cycles.use_denoising = False
scn.render.resolution_x, scn.render.resolution_y = 400, 640
w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.68, 1)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3.5
sun.rotation_euler = (math.radians(50), 0, math.radians(30)); scn.collection.objects.link(sun)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.2; cam.location = (0, -5, 0.95); cam.rotation_euler = (math.radians(90), 0, 0)
scn.render.filepath = out; bpy.ops.render.render(write_still=True)
