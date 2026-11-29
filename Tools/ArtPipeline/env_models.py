"""
Environment models for Sarvan Valley (Blender 4.x, background):
  * Poly Haven CC0 rocks / props: decimated to mobile budgets, LOD0-2, origin at the base, textures converted
    to the project's URP maps (BaseColor, Normal, MetalSmooth = R metallic, G AO, A smoothness)
  * procedural broadleaf trees (CC0, this project): tapered trunk + branches with ambientCG bark, alpha leaf-cluster
    cards composed from an ambientCG leaf atlas, crossed-quad far LOD with a rendered impostor texture

  blender -b -noaudio --python env_models.py -- <downloads_env_dir> <out_dir>
"""
import bpy, bmesh, sys, os, glob, math, random
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
os.makedirs(OUT, exist_ok=True)
from PIL import Image

# name -> (target tris LOD0, lod ratios, out folder)
PROPS = {
    "rock_07": (1800, (0.35, 0.1), "Rocks"), "rock_09": (1800, (0.35, 0.1), "Rocks"), "boulder_01": (2400, (0.35, 0.1), "Rocks"),
    "namaqualand_boulder_02": (2400, (0.35, 0.1), "Rocks"), "stone_01": (1200, (0.35, 0.12), "Rocks"),
    "old_military_crate": (2500, (0.4, 0.12), "Props"), "ammo_box": (1600, (0.4, 0.12), "Props"), "wooden_crate_01": (1200, (0.4, 0.12), "Props"),
    "wooden_military_crate": (2000, (0.4, 0.12), "Props"), "cement_bag": (844, (0.5, 0.2), "Props"), "old_tyre": (1400, (0.4, 0.15), "Props"),
    "barrel_03": (1473, (0.4, 0.15), "Props"), "metal_jerrycan_green": (1500, (0.4, 0.15), "Props"), "utility_box_01": (1500, (0.4, 0.15), "Props"),
    "covered_car": (5000, (0.35, 0.1), "Props"), "dead_tree_trunk": (2500, (0.35, 0.1), "Vegetation"), "tree_stump_01": (1200, (0.35, 0.12), "Vegetation"),
    "shrub_03": (1800, (0.4, 0.12), "Vegetation"), "fern_02": (1500, (0.4, 0.15), "Vegetation"), "weed_plant_02": (1500, (0.4, 0.15), "Vegetation"),
}

def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def sel(objs, active=None):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]

def decimate(o, ratio):
    sel([o]); d = o.modifiers.new("Dec", 'DECIMATE'); d.ratio = max(0.001, min(1.0, ratio))
    bpy.ops.object.modifier_apply(modifier="Dec")

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def unity_maps(tex_dir, prefix, out_dir, key):
    def find(sfx):
        m = sorted(glob.glob(os.path.join(tex_dir, f"*{sfx}*")))
        return m[0] if m else None
    os.makedirs(out_dir, exist_ok=True)
    d = find("_diff_") or find("_Color") or find("diff")
    if d: Image.open(d).convert("RGB").save(os.path.join(out_dir, f"T_{key}_BaseColor.jpg"), quality=92)
    n = find("_nor_gl_") or find("_NormalGL")
    if n: Image.open(n).convert("RGB").save(os.path.join(out_dir, f"T_{key}_Normal.png"), optimize=True)
    arm = find("_arm_")
    rough = find("_rough_") or find("_Roughness"); ao = find("_ao_") or find("_AmbientOcclusion"); met = find("_metal_") or find("_Metalness")
    size = Image.open(d).size if d else (1024, 1024)
    ms = np.zeros((size[1], size[0], 4), np.uint8); ms[..., 1] = 255; ms[..., 3] = 90
    def L(p): return np.asarray(Image.open(p).convert("L").resize(size))
    if arm:
        a = np.asarray(Image.open(arm).convert("RGB").resize(size)); ms[..., 0] = a[..., 2]; ms[..., 1] = a[..., 0]; ms[..., 3] = 255 - a[..., 1]
    else:
        if rough: ms[..., 3] = 255 - L(rough)
        if ao: ms[..., 1] = L(ao)
        if met: ms[..., 0] = L(met)
    Image.fromarray(ms, "RGBA").save(os.path.join(out_dir, f"T_{key}_MetalSmooth.png"), optimize=True)

def export(objs, path):
    sel(objs)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             bake_anim=False, path_mode='STRIP', mesh_smooth_type='OFF')

# ------------------------------------------------------------------ Poly Haven props / rocks
for name, (target, ratios, folder) in PROPS.items():
    d = os.path.join(SRC, "models", name)
    g = glob.glob(os.path.join(d, "*.gltf"))
    if not g: print("SKIP", name); continue
    clear()
    bpy.ops.import_scene.gltf(filepath=g[0])
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in meshes:
        if o.data.users > 1: o.data = o.data.copy()          # glTF instances share mesh data
        sel([o]); bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM'); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in list(bpy.data.objects):
        if o.type != 'MESH': bpy.data.objects.remove(o, do_unlink=True)
    sel(meshes); bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    # origin: bottom centre
    co = np.array([v.co[:] for v in o.data.vertices])
    mn, mx = co.min(0), co.max(0)
    o.data.transform(Matrix.Translation(Vector((-(mn[0] + mx[0]) / 2, -(mn[1] + mx[1]) / 2, -mn[2]))))
    # glTF meshes are split at UV seams: weld so the collapse decimator can work across seams (UVs stay per-loop)
    sel([o]); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.remove_doubles(threshold=0.0005); bpy.ops.object.mode_set(mode='OBJECT')
    t0 = tris(o)
    if t0 > target: decimate(o, target / t0)
    o.name = f"{name}_LOD0"; o.data.name = o.name
    lods = [o]
    for i, r in enumerate(ratios, 1):
        l = o.copy(); l.data = o.data.copy(); bpy.context.collection.objects.link(l); l.name = f"{name}_LOD{i}"; l.data.name = l.name
        decimate(l, r); lods.append(l)
    for m in {s.material for l in lods for s in l.material_slots if s.material}: m.name = f"M_{name}"
    out = os.path.join(OUT, folder, name); os.makedirs(out, exist_ok=True)
    export(lods, os.path.join(out, f"{name}.fbx"))
    unity_maps(os.path.join(d, "textures"), name, out, name)
    dims = (mx - mn)
    print("PROP", name, t0, "->", [tris(l) for l in lods], "dims", np.round(dims, 2).tolist())

# ------------------------------------------------------------------ leaf cluster texture (from ambientCG leaf atlas)
def leaf_cluster_texture(atlas_dir, out_path, seed, n=512):
    col = glob.glob(os.path.join(atlas_dir, "*_Color.jpg")) + glob.glob(os.path.join(atlas_dir, "*_Color.png"))
    opa = glob.glob(os.path.join(atlas_dir, "*_Opacity.jpg")) + glob.glob(os.path.join(atlas_dir, "*_Opacity.png"))
    if not col or not opa: return False
    c = Image.open(col[0]).convert("RGB"); a = Image.open(opa[0]).convert("L")
    W, H = c.size
    rgba = Image.merge("RGBA", (*c.split(), a.resize(c.size)))
    # find individual leaves (connected opaque regions) on a coarse grid
    A = np.asarray(a.resize((W // 8, H // 8))) > 128
    from collections import deque
    seen = np.zeros_like(A); boxes = []
    for y in range(A.shape[0]):
        for x in range(A.shape[1]):
            if A[y, x] and not seen[y, x]:
                q = deque([(y, x)]); seen[y, x] = 1; ys, xs = [], []
                while q:
                    yy, xx = q.popleft(); ys.append(yy); xs.append(xx)
                    for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                        ny, nx = yy + dy, xx + dx
                        if 0 <= ny < A.shape[0] and 0 <= nx < A.shape[1] and A[ny, nx] and not seen[ny, nx]: seen[ny, nx] = 1; q.append((ny, nx))
                if len(ys) > 30: boxes.append((min(xs) * 8, min(ys) * 8, (max(xs) + 1) * 8, (max(ys) + 1) * 8))
    leaves = [rgba.crop(b) for b in boxes] or [rgba]
    rnd = random.Random(seed)
    out = Image.new("RGBA", (n, n), (40, 55, 25, 0))
    for i in range(140):
        lf = rnd.choice(leaves)
        s = rnd.uniform(0.1, 0.2) * n / max(lf.size)
        lf2 = lf.resize((max(4, int(lf.size[0] * s)), max(4, int(lf.size[1] * s)))).rotate(rnd.uniform(0, 360), expand=True)
        # darker toward the centre of the cluster (self shadowing)
        r = rnd.random() ** 0.6 * 0.42
        ang = rnd.uniform(0, 2 * math.pi)
        x = int(n / 2 + math.cos(ang) * r * n - lf2.size[0] / 2); y = int(n / 2 + math.sin(ang) * r * n - lf2.size[1] / 2)
        shade = 0.55 + 0.45 * (r / 0.42)
        px = np.asarray(lf2).astype(np.float32); px[..., :3] *= shade
        out.alpha_composite(Image.fromarray(px.clip(0, 255).astype(np.uint8), "RGBA"), (x, y))
    out.save(out_path)
    return True

# ------------------------------------------------------------------ procedural trees
def ring_tube(bm, pts, radii, segs, uv_v0=0.0, uv_scale=1.0):
    """tapered tube through pts; returns nothing (adds to bm) with cylindrical UVs (u around, v along, metres)."""
    uvl = bm.loops.layers.uv.verify()
    rings = []
    v_along = [0.0]
    for i in range(1, len(pts)): v_along.append(v_along[-1] + (pts[i] - pts[i - 1]).length)
    for i, (p, r) in enumerate(zip(pts, radii)):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = d.orthogonal().normalized(); b = d.cross(a).normalized()
        ring = [bm.verts.new(p + (a * math.cos(2 * math.pi * k / segs) + b * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)]
        rings.append(ring)
    for i in range(len(rings) - 1):
        for k in range(segs):
            k2 = (k + 1) % segs
            f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]))
            for l, (kk, ii) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                l[uvl].uv = (kk / segs * uv_scale, (uv_v0 + v_along[ii]) * 0.5)

def card(bm, centre, size, normal, up, uvl):
    right = up.cross(normal).normalized() * size / 2; upv = up.normalized() * size / 2
    vs = [bm.verts.new(centre - right - upv), bm.verts.new(centre + right - upv), bm.verts.new(centre + right + upv), bm.verts.new(centre - right + upv)]
    f = bm.faces.new(vs)
    for l, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): l[uvl].uv = uv
    return f

def build_tree(name, seed, bark_mat, leaf_mat, height=9.5, n_branches=9, n_cards=110):
    rnd = random.Random(seed)
    bm_t = bmesh.new(); bm_l = bmesh.new(); uvl = bm_l.loops.layers.uv.verify()
    # trunk: gentle S-curve
    pts, radii = [], []
    lean = Vector((rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3), 0))
    for i in range(9):
        t = i / 8
        pts.append(Vector((0, 0, t * height * 0.82)) + lean * t * t + Vector((math.sin(t * 5 + seed) * 0.08, math.cos(t * 4 + seed) * 0.08, 0)))
        radii.append(0.3 * (1 - t) ** 1.3 + 0.05 + (0.08 if i == 0 else 0))
    ring_tube(bm_t, pts, radii, 8, 0, 1.5)
    tips = []
    for bi in range(n_branches):
        h = rnd.uniform(0.35, 0.85)
        base = pts[int(h * 8)]
        ang = bi / n_branches * 2 * math.pi + rnd.uniform(-0.3, 0.3)
        out = Vector((math.cos(ang), math.sin(ang), rnd.uniform(0.35, 0.9))).normalized()
        L = rnd.uniform(2.2, 3.6) * (1.15 - h * 0.5)
        bp = [base + out * L * k / 3 + Vector((0, 0, -0.15 * (k / 3) ** 2 * L)) for k in range(4)]
        ring_tube(bm_t, bp, [0.09 * (1 - h * 0.5), 0.06, 0.04, 0.02], 5, 0, 1.0)
        tips.append((bp[-1], out)); tips.append((bp[2], out))
    tips.append((pts[-1], Vector((0, 0, 1)))); tips.append((pts[-2], Vector((0, 0, 1))))
    # leaf cards around branch tips (two crossed cards per cluster, random orientation, sized 1.2-2.0 m)
    for c in range(n_cards):
        tip, out = rnd.choice(tips)
        centre = tip + Vector((rnd.gauss(0, 0.9), rnd.gauss(0, 0.9), rnd.gauss(0.3, 0.6)))
        size = rnd.uniform(1.2, 2.0)
        nrm = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.3, 0.6))).normalized()
        up = Vector((0, 0, 1)).cross(nrm).normalized() if abs(nrm.z) < 0.95 else Vector((1, 0, 0))
        card(bm_l, centre, size, nrm, nrm.cross(up).normalized(), uvl)
    objs = []
    for bm, mat, suffix in ((bm_t, bark_mat, "Trunk"), (bm_l, leaf_mat, "Leaves")):
        me = bpy.data.meshes.new(name + suffix); bm.to_mesh(me); bm.free()
        o = bpy.data.objects.new(name + suffix, me); bpy.context.collection.objects.link(o); o.data.materials.append(mat)
        for p in me.polygons: p.use_smooth = suffix == "Trunk"
        objs.append(o)
    # leaf normals point away from the canopy centre (soft, volumetric shading of the cards)
    leaves = objs[1]; centre = Vector((0, 0, height * 0.65))
    sel([leaves])
    leaves.data.normals_split_custom_set_from_vertices([((v.co - centre).normalized())[:] for v in leaves.data.vertices])
    sel(objs); bpy.ops.object.join()
    t = bpy.context.view_layer.objects.active; t.name = name + "_LOD0"; t.data.name = t.name
    return t

def impostor(tree, out_png, size=256):
    scn = bpy.context.scene
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 16; scn.cycles.use_denoising = False
    scn.render.film_transparent = True; scn.render.resolution_x = scn.render.resolution_y = size
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.7, 0.75, 0.8, 1)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3; sun.rotation_euler = (0.8, 0, 0.6); scn.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    dims = tree.dimensions; H = max(dims.z, dims.x, dims.y) * 1.05
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = H
    cam.location = (0, -30, H / 2); cam.rotation_euler = (math.radians(90), 0, 0)
    scn.render.filepath = out_png; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(sun, do_unlink=True); bpy.data.objects.remove(cam, do_unlink=True)
    return H

veg = os.path.join(OUT, "Vegetation"); os.makedirs(veg, exist_ok=True)
leaf_dir = os.path.join(SRC, "acg", "LeafSet010")
bark_dir = os.path.join(SRC, "acg", "Bark012")
ok = leaf_cluster_texture(leaf_dir, os.path.join(veg, "T_LeafCluster_BaseColor.png"), 3)
if ok:
    for f, k in (("_Color.jpg", "BaseColor.jpg"), ("_NormalGL.jpg", "Normal.png")):
        m = glob.glob(os.path.join(bark_dir, "*" + f))
        if m: Image.open(m[0]).convert("RGB").save(os.path.join(veg, "T_Bark_" + k), **({"quality": 92} if k.endswith("jpg") else {}))
    for i, seed in enumerate((11, 23)):
        clear()
        bark = bpy.data.materials.new("M_Bark"); leaf = bpy.data.materials.new("M_Leaves")
        for m, tex in ((bark, os.path.join(veg, "T_Bark_BaseColor.jpg")), (leaf, os.path.join(veg, "T_LeafCluster_BaseColor.png"))):
            m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
            if os.path.exists(tex):
                ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = bpy.data.images.load(tex)
                nt.links.new(ti.outputs["Color"], b.inputs["Base Color"])
                if m is leaf: nt.links.new(ti.outputs["Alpha"], b.inputs["Alpha"]); m.blend_method = 'CLIP'
        name = f"Tree_Broadleaf_{i}"
        t = build_tree(name, seed, bark, leaf)
        lod1 = t.copy(); lod1.data = t.data.copy(); bpy.context.collection.objects.link(lod1); lod1.name = name + "_LOD1"; lod1.data.name = lod1.name
        decimate(lod1, 0.45)
        imp_png = os.path.join(veg, f"T_{name}_Impostor.png")
        H = impostor(t, imp_png)
        # LOD2: two crossed quads with the impostor (4 triangles)
        bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
        for ang in (0, math.pi / 2):
            d = Vector((math.cos(ang), math.sin(ang), 0)) * H / 2
            vs = [bm.verts.new(Vector((0, 0, 0)) - d), bm.verts.new(d), bm.verts.new(d + Vector((0, 0, H))), bm.verts.new(-d + Vector((0, 0, H)))]
            f = bm.faces.new(vs)
            for l, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): l[uvl].uv = uv
        me = bpy.data.meshes.new(name + "_LOD2"); bm.to_mesh(me); bm.free()
        imp = bpy.data.materials.new(f"M_{name}_Impostor"); me.materials.append(imp)
        l2 = bpy.data.objects.new(name + "_LOD2", me); bpy.context.collection.objects.link(l2)
        out = os.path.join(veg, name); os.makedirs(out, exist_ok=True)
        export([t, lod1, l2], os.path.join(out, f"{name}.fbx"))
        print("TREE", name, tris(t), tris(lod1), tris(l2), "height", round(H, 1))
print("ENV DONE")
