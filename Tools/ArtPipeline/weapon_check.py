"""Validates exported weapon FBX files: same camera for all, attach points drawn as coloured spheres.
blender -b -noaudio --python weapon_check.py -- <out.png> <A.fbx> [<B.fbx> ...]"""
import bpy, sys, math, os
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
out, files = argv[0], argv[1:]
COL = {"Muzzle": (1, 0, 0), "Grip_R": (0, 1, 0), "Grip_L": (0, 0.3, 1), "Sight": (1, 1, 0), "MagWell": (0, 1, 1), "Eject": (1, 0, 1)}
tiles = []
from PIL import Image
for f in files:
    bpy.ops.wm.read_factory_settings(use_empty=True); scn = bpy.context.scene
    bpy.ops.import_scene.fbx(filepath=f)
    base = os.path.dirname(f); wid = os.path.basename(f)[:-4]
    for o in list(bpy.data.objects):
        if o.type == 'MESH' and ("LOD1" in o.name or "LOD2" in o.name): o.hide_render = True
    # textures
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        key = m.name.replace("M_", "T_")
        cands = [os.path.join(base, key + "_BaseColor.png"), os.path.join(base, key + "_BaseColor.jpg")]
        for c in cands:
            if os.path.exists(c):
                nt = m.node_tree; t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(c)
                nt.links.new(t.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"]); break
    mk = {}
    for o in list(bpy.data.objects):
        if o.type == 'EMPTY' and o.name.split(".")[0] in COL:
            n = o.name.split(".")[0]
            bpy.ops.mesh.primitive_uv_sphere_add(radius=0.012, location=o.matrix_world.translation)
            s = bpy.context.object; m = bpy.data.materials.new("mk" + n); m.use_nodes = True
            em = m.node_tree.nodes.new("ShaderNodeEmission"); em.inputs[0].default_value = (*COL[n], 1); em.inputs[1].default_value = 4
            m.node_tree.links.new(em.outputs[0], m.node_tree.nodes["Material Output"].inputs[0]); s.data.materials.append(m)
            mk[n] = tuple(round(x, 3) for x in o.matrix_world.translation)
    print("MARKERS", wid, mk)
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 16; scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 700, 300
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.6, 0.62, 0.66, 1)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3; sun.rotation_euler = (0.9, 0, -1.2); scn.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1.45
    # view from the weapon's RIGHT side (-X in Blender): muzzle (-Y) appears on the right of the image
    cam.location = (-2.0, -0.3, 0.0); cam.rotation_euler = (math.radians(90), 0, math.radians(-90))
    p = out.replace(".png", f"_{wid}.png"); scn.render.filepath = p; bpy.ops.render.render(write_still=True); tiles.append(p)
sheet = Image.new("RGB", (1400, 300 * ((len(tiles) + 1) // 2)), "white")
for i, p in enumerate(tiles): sheet.paste(Image.open(p).convert("RGB"), ((i % 2) * 700, (i // 2) * 300))
sheet.save(out)
