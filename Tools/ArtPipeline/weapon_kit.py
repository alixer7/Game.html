"""
Procedural hard-surface weapon kit (Blender 4.x, background). Builds the project's own fictional weapons from
side profiles + parametric parts, bakes a weathered PBR texture set (one material per weapon), writes LODs and
attach points, and exports FBX for Unity.

  blender -b -noaudio --python weapon_kit.py -- <WeaponId> <out_dir> [--preview out.png] [--nobake]

Conventions (Blender): barrel along -Y (Unity +Z), top +Z (Unity +Y), right side = -X (Unity +X).
Origin = trigger. Units metres. Objects exported:
  <Id>_LOD0/1/2      static body (single material, baked atlas)
  <Id>_Mag           magazine / ammo box / shell (separate, animated in reloads)
  <Id>_Bolt          charging handle / bolt / pump (separate, animated)
  empties: Muzzle, Eject, Grip_R, Grip_L, Sight (eye point for ADS: camera on this line), MagWell
"""
import bpy, bmesh, sys, os, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
WID, OUT = argv[0], argv[1]
PREVIEW = argv[argv.index("--preview") + 1] if "--preview" in argv else None
BAKE = "--nobake" not in argv
TEX = 1024
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene

# ------------------------------------------------------------------ materials (procedural, baked later)
def mat_metal(name, col=(0.045, 0.047, 0.05), rough=0.42, wear=0.35):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; L = nt.links
    b = N["Principled BSDF"]
    geo = N.new("ShaderNodeNewGeometry"); ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.5; ramp.color_ramp.elements[1].position = 0.56
    L.new(geo.outputs["Pointiness"], ramp.inputs["Fac"])
    noise = N.new("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 180; noise.inputs["Detail"].default_value = 8
    mul = N.new("ShaderNodeMath"); mul.operation = 'MULTIPLY'
    L.new(ramp.outputs["Color"], mul.inputs[0]); L.new(noise.outputs["Fac"], mul.inputs[1])
    wearf = N.new("ShaderNodeMath"); wearf.operation = 'MULTIPLY'; wearf.inputs[1].default_value = wear * 2.2
    L.new(mul.outputs[0], wearf.inputs[0])
    mix = N.new("ShaderNodeMix"); mix.data_type = 'RGBA'
    mix.inputs[6].default_value = (*col, 1); mix.inputs[7].default_value = (0.32, 0.31, 0.30, 1)
    L.new(wearf.outputs[0], mix.inputs[0]); L.new(mix.outputs[2], b.inputs["Base Color"])
    # fine grain colour variation (parkerising / cerakote)
    n2 = N.new("ShaderNodeTexNoise"); n2.inputs["Scale"].default_value = 60
    rmix = N.new("ShaderNodeMapRange"); rmix.inputs["To Min"].default_value = rough - 0.12; rmix.inputs["To Max"].default_value = rough + 0.12
    L.new(n2.outputs["Fac"], rmix.inputs["Value"])
    rw = N.new("ShaderNodeMix"); rw.data_type = 'FLOAT'; rw.inputs[3].default_value = 0.25
    L.new(wearf.outputs[0], rw.inputs[0]); L.new(rmix.outputs["Result"], rw.inputs[2]); L.new(rw.outputs[0], b.inputs["Roughness"])
    met = N.new("ShaderNodeMix"); met.data_type = 'FLOAT'; met.inputs[2].default_value = 0.75; met.inputs[3].default_value = 1.0
    L.new(wearf.outputs[0], met.inputs[0]); L.new(met.outputs[0], b.inputs["Metallic"])
    bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.08
    L.new(n2.outputs["Fac"], bump.inputs["Height"]); L.new(bump.outputs["Normal"], b.inputs["Normal"])
    return m

def mat_polymer(name, col=(0.03, 0.03, 0.032), rough=0.62, stipple=0.25):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; L = nt.links
    b = N["Principled BSDF"]
    geo = N.new("ShaderNodeNewGeometry"); ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.52; ramp.color_ramp.elements[1].position = 0.6
    L.new(geo.outputs["Pointiness"], ramp.inputs["Fac"])
    mix = N.new("ShaderNodeMix"); mix.data_type = 'RGBA'
    mix.inputs[6].default_value = (*col, 1); mix.inputs[7].default_value = tuple(min(1, c * 2.2 + 0.05) for c in col) + (1,)
    f = N.new("ShaderNodeMath"); f.operation = 'MULTIPLY'; f.inputs[1].default_value = 0.6
    L.new(ramp.outputs["Color"], f.inputs[0]); L.new(f.outputs[0], mix.inputs[0]); L.new(mix.outputs[2], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = 0.0
    vor = N.new("ShaderNodeTexVoronoi"); vor.inputs["Scale"].default_value = 420
    bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = stipple
    L.new(vor.outputs["Distance"], bump.inputs["Height"]); L.new(bump.outputs["Normal"], b.inputs["Normal"])
    return m

def mat_wood(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; N = nt.nodes; L = nt.links
    b = N["Principled BSDF"]
    tc = N.new("ShaderNodeTexCoord"); mp = N.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (40, 2.5, 40)
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    wave = N.new("ShaderNodeTexWave"); wave.inputs["Scale"].default_value = 3; wave.inputs["Distortion"].default_value = 6; wave.inputs["Detail"].default_value = 4
    L.new(mp.outputs["Vector"], wave.inputs["Vector"])
    ramp = N.new("ShaderNodeValToRGB"); ramp.color_ramp.elements[0].color = (0.12, 0.05, 0.025, 1); ramp.color_ramp.elements[1].color = (0.30, 0.14, 0.06, 1)
    L.new(wave.outputs["Fac"], ramp.inputs["Fac"]); L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.5
    bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.05
    L.new(wave.outputs["Fac"], bump.inputs["Height"]); L.new(bump.outputs["Normal"], b.inputs["Normal"])
    return m

def mat_glass(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.02, 0.05, 0.06, 1); b.inputs["Roughness"].default_value = 0.05; b.inputs["Metallic"].default_value = 0.6
    return m

def mat_brass(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.55, 0.38, 0.14, 1); b.inputs["Roughness"].default_value = 0.35; b.inputs["Metallic"].default_value = 1.0
    return m

MATS = {}
MAG_EXTRA = []
def M(kind, **kw):
    key = kind + str(sorted(kw.items()))
    if key not in MATS:
        MATS[key] = {"metal": mat_metal, "polymer": mat_polymer, "wood": mat_wood, "glass": mat_glass, "brass": mat_brass}[kind](f"{kind}_{len(MATS)}", **kw)
    return MATS[key]

# ------------------------------------------------------------------ geometry helpers (f = forward, u = up)
def P(f, u, x=0.0): return Vector((x, -f, u))
def finish(obj, mat, bevel=0.0015, segs=2, smooth=True):
    obj.data.materials.append(mat)
    if bevel > 0:
        md = obj.modifiers.new("Bevel", 'BEVEL'); md.width = bevel; md.segments = segs; md.limit_method = 'ANGLE'; md.angle_limit = math.radians(35)
        md.harden_normals = True
    if smooth:
        for p in obj.data.polygons: p.use_smooth = True
    return obj

def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); scn.collection.objects.link(o); return o

def profile(name, pts, width, mat, x=0.0, bevel=0.0022, segs=3, taper=None, sub=0):
    """extrude a closed (forward, up) polygon symmetrically along X. taper(f, u) -> width multiplier
    (narrower grip bottoms, magazine floors, stock combs...). sub > 0 inserts loops so the taper is smooth."""
    bm = bmesh.new()
    vs = [bm.verts.new(P(f, u, x - width / 2)) for f, u in pts]
    face = bm.faces.new(vs)
    if face.normal.x > 0: face.normal_flip()
    r = bmesh.ops.extrude_face_region(bm, geom=[face])
    nv = [e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=Vector((width, 0, 0)), verts=nv)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if taper:
        for v in bm.verts:
            k = taper(-v.co.y, v.co.z)
            v.co.x = x + (v.co.x - x) * k
    return finish(new_obj(name, bm), mat, bevel, segs)

def cylx(name, f, u, r, length, mat, x=0.0, segs=12):
    """small cylinder across the gun (pins, buttons, screws)."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r, depth=length)
    bmesh.ops.rotate(bm, cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 3, 'Y'), verts=bm.verts)
    bmesh.ops.translate(bm, vec=P(f, u, x), verts=bm.verts)
    return finish(new_obj(name, bm), mat, 0.0005, 1)

def octa(name, f0, f1, r, mat, u=0.0, x=0.0):
    """octagonal tube along the barrel axis (free-float handguard)."""
    o = cyl(name, f0, f1, r, mat, u=u, x=x, segs=8, bevel=0.003)
    c = P((f0 + f1) / 2, u, x)
    o.data.transform(Matrix.Translation(c) @ Matrix.Rotation(math.radians(22.5), 4, 'Y') @ Matrix.Translation(-c))
    return o

def cyl(name, f0, f1, r0, mat, u=0.0, x=0.0, r1=None, segs=20, bevel=0.0008, caps=True):
    r1 = r0 if r1 is None else r1
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=segs, radius1=r0, radius2=r1, depth=abs(f1 - f0))
    bmesh.ops.rotate(bm, cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 3, 'X'), verts=bm.verts)
    bmesh.ops.translate(bm, vec=P((f0 + f1) / 2, u, x), verts=bm.verts)
    # cone axis now along -Y: radius1 at +Y end (rear) -> ok for f0<f1
    return finish(new_obj(name, bm), mat, bevel, 1)

def box(name, f0, f1, u0, u1, w, mat, x=0.0, bevel=0.0012):
    return profile(name, [(f0, u0), (f1, u0), (f1, u1), (f0, u1)], w, mat, x, bevel)

def rail(name, f0, f1, u, mat, x=0.0, w=0.021):
    objs = [box(name, f0, f1, u, u + 0.006, w, mat, x, 0.0008)]
    n = int((f1 - f0) / 0.0101)
    bm = bmesh.new()
    for i in range(n):
        ff = f0 + 0.003 + i * 0.0101
        geom = bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((w, 0.0052, 0.0045)), verts=geom["verts"])
        bmesh.ops.translate(bm, vec=P(ff + 0.0026, u + 0.0082, x), verts=geom["verts"])
    t = new_obj(name + "_teeth", bm); finish(t, mat, 0.0006, 1, smooth=False); objs.append(t)
    return objs

def cut(target, cutter):
    md = target.modifiers.new("Cut", 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = cutter; md.solver = 'FAST'
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_move_to_index(modifier="Cut", index=0)
    bpy.ops.object.modifier_apply(modifier="Cut")
    bpy.data.objects.remove(cutter, do_unlink=True)

def slots(target, f0, f1, u, count, length, height, depth_w, x=0.0):
    """row of rounded slots through the part (vent / M-LOK)."""
    bm = bmesh.new()
    step = (f1 - f0) / count
    for i in range(count):
        c = f0 + step * (i + 0.5)
        geom = bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector((depth_w, length, height)), verts=geom["verts"])
        bmesh.ops.translate(bm, vec=P(c, u, x), verts=geom["verts"])
    cutter = new_obj("cutter", bm); cut(target, cutter)

def empty(name, f, u, x=0.0, rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None); e.location = P(f, u, x); e.rotation_euler = rot; e.empty_display_size = 0.02
    scn.collection.objects.link(e); return e

def curved_mag(name, f_top, u_top, depth, length, width, curve, mat, ribs=3):
    base = [(f_top - 0.004 + curve, u_top - length + 0.004), (f_top + depth + 0.006 + curve * 0.8, u_top - length + 0.004),
            (f_top + depth + 0.006 + curve * 0.8, u_top - length - 0.012), (f_top - 0.004 + curve, u_top - length - 0.012)]
    MAG_EXTRA.append(profile(name + "Base", base, width * 1.12, mat, 0.0, 0.002, 2))
    """box magazine with forward curvature (AR/AK style)."""
    pts = []
    n = 8
    for i in range(n + 1):
        t = i / n; uu = u_top - length * t; ff = f_top + curve * t * t
        pts.append((ff + depth, uu))
    for i in range(n, -1, -1):
        t = i / n; uu = u_top - length * t; ff = f_top + curve * t * t * 0.8
        pts.append((ff, uu))
    o = profile(name, pts, width, mat, 0.0, 0.0025, 3, taper=lambda f, u: 1.0 - 0.12 * min(1.0, max(0.0, (u_top - u) / length)))
    for i in range(ribs):
        uu = u_top - length * (0.3 + 0.18 * i)
        slots(o, f_top + curve * ((u_top - uu) / length) ** 2 + 0.01, f_top + depth - 0.01, uu, 1, depth - 0.03, 0.004, 0.006, x=width / 2)
        slots(o, f_top + curve * ((u_top - uu) / length) ** 2 + 0.01, f_top + depth - 0.01, uu, 1, depth - 0.03, 0.004, 0.006, x=-width / 2)
    return o

# ------------------------------------------------------------------ weapon definitions
def scope(prefix, f_eye, f_obj, u, r_tube, r_obj, mat, glass, mount_mat):
    parts = [cyl(prefix + "Tube", f_eye + 0.05, f_obj - 0.05, r_tube, mat, u=u),
             cyl(prefix + "Eye", f_eye, f_eye + 0.06, r_tube * 1.35, mat, u=u, r1=r_tube),
             cyl(prefix + "Obj", f_obj - 0.07, f_obj, r_tube, mat, u=u, r1=r_obj),
             cyl(prefix + "Turret", f_eye + 0.10, f_eye + 0.13, 0.012, mat, u=u + r_tube + 0.008),
             cyl(prefix + "LensF", f_obj - 0.002, f_obj + 0.001, r_obj * 0.88, glass, u=u, bevel=0),
             cyl(prefix + "LensR", f_eye - 0.002, f_eye + 0.001, r_tube * 1.15, glass, u=u, bevel=0)]
    for fm in (f_eye + 0.07, f_obj - 0.10):
        parts.append(box(prefix + "Ring", fm - 0.009, fm + 0.009, u - r_tube - 0.012, u + r_tube * 0.4, 0.03, mount_mat))
    return parts

def red_dot(prefix, f, u, mat, glass):
    return [box(prefix + "Base", f - 0.03, f + 0.035, u, u + 0.012, 0.028, mat),
            cyl(prefix + "Body", f - 0.028, f + 0.03, 0.019, mat, u=u + 0.03),
            cyl(prefix + "Glass", f + 0.028, f + 0.032, 0.015, glass, u=u + 0.03, bevel=0),
            cyl(prefix + "GlassR", f - 0.029, f - 0.025, 0.015, glass, u=u + 0.03, bevel=0)]

def build(wid):
    metal = M("metal"); dark = M("metal", col=(0.03, 0.032, 0.034), rough=0.5, wear=0.2)
    poly = M("polymer"); glass = M("glass")
    S = {}   # attach points: name -> (f,u,x)
    body, mag, bolt = [], [], []
    if wid in ("BR7", "CB4", "DMR8"):
        fde = M("polymer", col=(0.15, 0.115, 0.07), rough=0.68) if wid != "CB4" else poly
        long_ = {"BR7": 0.46, "CB4": 0.30, "DMR8": 0.56}[wid]
        # lower + upper receiver
        body.append(profile("Lower", [(-0.075, -0.005), (0.10, -0.005), (0.12, -0.03), (0.13, -0.035), (0.13, 0.016), (-0.075, 0.016)], 0.026, metal))
        up = profile("Upper", [(-0.085, 0.016), (0.175, 0.016), (0.175, 0.06), (-0.085, 0.06)], 0.030, metal)
        slots(up, 0.0, 0.07, 0.037, 1, 0.065, 0.016, 0.012, x=-0.016)       # ejection port (right side)
        body.append(up)
        body += rail("TopRail", -0.08, 0.17, 0.06, metal)
        # handguard with M-LOK slots
        if wid == "CB4":
            hg = profile("Handguard", [(0.175, 0.012), (0.175 + long_ * 0.72, 0.014), (0.175 + long_ * 0.72, 0.06), (0.175, 0.062)], 0.042, dark, bevel=0.004, segs=3)
            for xs in (-0.022, 0.022): slots(hg, 0.2, 0.175 + long_ * 0.68, 0.032, max(3, int(long_ * 12)), 0.024, 0.009, 0.012, x=xs)
        else:
            hg = octa("Handguard", 0.175, 0.175 + long_ * 0.72, 0.03, fde, u=0.037)
            for xs in (-0.03, 0.03): slots(hg, 0.21, 0.175 + long_ * 0.68, 0.037, max(3, int(long_ * 11)), 0.03, 0.008, 0.016, x=xs)
            slots(hg, 0.21, 0.175 + long_ * 0.68, 0.007, max(3, int(long_ * 11)), 0.03, 0.016, 0.008)
        body.append(hg)
        body += rail("HgRail", 0.18, 0.175 + long_ * 0.72, 0.062, metal)
        body.append(cyl("Barrel", 0.17, 0.175 + long_, 0.0095, dark, u=0.037))
        body.append(cyl("Muzzle", 0.175 + long_, 0.175 + long_ + 0.055, 0.013, dark, u=0.037))
        slots(body[-1], 0.175 + long_ + 0.01, 0.175 + long_ + 0.05, 0.037, 4, 0.006, 0.03, 0.03)
        S["Muzzle"] = (0.175 + long_ + 0.055, 0.037, 0)
        # pistol grip + trigger guard + trigger
        body.append(profile("Grip", [(-0.012, -0.004), (0.028, -0.004), (0.02, -0.03), (0.012, -0.07), (0.006, -0.105), (-0.012, -0.112), (-0.03, -0.11), (-0.04, -0.1), (-0.03, -0.05)], 0.03, poly, bevel=0.005, segs=4, taper=lambda f, u: 1.0 - 0.18 * min(1, max(0, -u / 0.11))))
        body.append(profile("Guard", [(-0.005, -0.012), (0.075, -0.012), (0.075, -0.03), (0.0, -0.035), (-0.005, -0.03)], 0.012, metal))
        for ff, uu in ((-0.06, 0.003), (0.105, 0.003), (-0.06, 0.035)): body.append(cylx("Pin", ff, uu, 0.0035, 0.034, metal))
        body.append(cylx("MagCatch", 0.03, -0.004, 0.0055, 0.032, metal))
        body.append(cylx("FwdAssist", -0.045, 0.045, 0.006, 0.05, metal, x=-0.012))
        body.append(box("DustCover", 0.0, 0.07, 0.024, 0.05, 0.0325, dark, bevel=0.0008))
        body.append(profile("Deflector", [(-0.01, 0.05), (0.01, 0.05), (0.01, 0.062), (-0.01, 0.058)], 0.012, metal, x=-0.018))
        slots(body[-1], 0.005, 0.07, -0.022, 1, 0.06, 0.01, 0.03)
        body.append(box("Trigger", 0.018, 0.026, -0.03, -0.005, 0.006, metal, bevel=0.0008))
        # stock: buffer tube + adjustable stock
        body.append(cyl("Buffer", -0.27, -0.075, 0.016, metal, u=0.035))
        stk = [(-0.29, 0.06), (-0.16, 0.055), (-0.15, 0.02), (-0.2, -0.045), (-0.3, -0.075), (-0.305, 0.06)]
        if wid == "DMR8": stk = [(-0.33, 0.075), (-0.15, 0.06), (-0.14, 0.015), (-0.2, -0.04), (-0.33, -0.085), (-0.34, 0.075)]
        body.append(profile("Stock", stk, 0.042, fde if wid != "CB4" else poly, bevel=0.006, segs=4, taper=lambda f, u: 1.0 - 0.25 * max(0.0, (u - 0.02) / 0.06)))
        body.append(cylx("SlingLoop", stk[2][0] - 0.03, -0.01, 0.006, 0.046, metal))
        body.append(box("ButtPad", -0.31 if wid != "DMR8" else -0.355, -0.295 if wid != "DMR8" else -0.335, -0.08, 0.065, 0.042, M("polymer", col=(0.02, 0.02, 0.02), rough=0.8)))
        # magazine
        mcurve = 0.02 if wid != "DMR8" else 0.0
        mlen = {"BR7": 0.15, "CB4": 0.17, "DMR8": 0.10}[wid]
        mag.append(curved_mag("Mag", 0.045, 0.0, 0.075 if wid != "BR7" else 0.085, mlen, 0.022 if wid != "BR7" else 0.027, mcurve, poly if wid == "CB4" else dark))
        S["MagWell"] = (0.08, -0.005, 0)
        # charging handle (rear of upper)
        bolt.append(box("ChargingHandle", -0.10, -0.07, 0.048, 0.058, 0.05, metal))
        # sights
        if wid == "CB4": body += red_dot("Dot", 0.02, 0.066, dark, glass); S["Sight"] = (-0.1, 0.096, 0)
        elif wid == "BR7":
            body += scope("Opt", -0.04, 0.12, 0.10, 0.017, 0.024, dark, glass, metal); S["Sight"] = (-0.12, 0.10, 0)
        else:
            body += scope("Opt", -0.07, 0.22, 0.105, 0.016, 0.027, dark, glass, metal); S["Sight"] = (-0.16, 0.105, 0)
            body.append(box("Bipod", 0.175 + long_ * 0.6, 0.175 + long_ * 0.66, -0.005, 0.012, 0.03, metal))
        S["Grip_R"] = (0.0, -0.05, 0); S["Grip_L"] = ({"BR7": 0.25, "CB4": 0.23, "DMR8": 0.26}[wid], 0.0, 0); S["Eject"] = (0.035, 0.04, -0.018)
    elif wid == "SMG9":
        body.append(profile("Receiver", [(-0.12, 0.0), (0.20, 0.0), (0.20, 0.03), (0.17, 0.065), (-0.12, 0.065)], 0.034, metal))
        slots(body[-1], 0.03, 0.08, 0.045, 1, 0.045, 0.014, 0.012, x=-0.018)
        body += rail("TopRail", -0.10, 0.12, 0.065, metal)
        body.append(profile("Fore", [(0.08, -0.03), (0.21, -0.025), (0.22, 0.03), (0.08, 0.03)], 0.046, poly, bevel=0.004, segs=3))
        slots(body[-1], 0.10, 0.2, -0.008, 5, 0.012, 0.03, 0.06)
        body.append(cyl("Barrel", 0.2, 0.30, 0.0085, dark, u=0.035))
        body.append(cyl("Muzzle", 0.30, 0.33, 0.012, dark, u=0.035))
        S["Muzzle"] = (0.33, 0.035, 0)
        body.append(profile("Grip", [(-0.015, 0.0), (0.03, 0.0), (0.01, -0.1), (-0.03, -0.105), (-0.04, -0.095)], 0.03, poly, bevel=0.003, segs=3))
        body.append(profile("Guard", [(-0.005, -0.006), (0.07, -0.006), (0.07, -0.028), (0.0, -0.032)], 0.012, poly))
        slots(body[-1], 0.006, 0.065, -0.018, 1, 0.055, 0.01, 0.03)
        body.append(box("Trigger", 0.018, 0.026, -0.026, 0.0, 0.006, metal, 0.0008))
        # folding stock (struts)
        for xs in (0.016, -0.016):
            body.append(cyl("StockStrutT", -0.29, -0.12, 0.0045, metal, u=0.046, x=xs, segs=10))
            body.append(cyl("StockStrutB", -0.29, -0.12, 0.0045, metal, u=-0.012, x=xs, segs=10))
        body.append(profile("StockButt", [(-0.305, 0.07), (-0.285, 0.07), (-0.285, -0.06), (-0.305, -0.07)], 0.045, poly, bevel=0.004))
        body.append(cylx("StockHinge", -0.125, 0.017, 0.007, 0.04, metal))
        mag.append(curved_mag("Mag", 0.04, 0.0, 0.05, 0.19, 0.022, 0.035, dark))
        S["MagWell"] = (0.065, 0.0, 0)
        bolt.append(cyl("CockingTube", 0.13, 0.19, 0.008, metal, u=0.075, x=0.0))
        bolt.append(box("CockingHandle", 0.17, 0.185, 0.068, 0.082, 0.05, metal))
        body.append(cyl("FrontSight", 0.17, 0.185, 0.012, metal, u=0.08))
        body.append(box("RearSight", -0.1, -0.08, 0.065, 0.088, 0.03, metal))
        S["Sight"] = (-0.12, 0.084, 0)
        S["Grip_R"] = (0.0, -0.05, 0); S["Grip_L"] = (0.15, -0.005, 0); S["Eject"] = (0.055, 0.045, -0.018)
    elif wid == "LMG6":
        body.append(profile("Receiver", [(-0.14, -0.01), (0.20, -0.01), (0.20, 0.075), (-0.14, 0.075)], 0.05, metal))
        body.append(profile("TopCover", [(-0.12, 0.075), (0.16, 0.075), (0.15, 0.095), (-0.11, 0.095)], 0.052, dark))
        body += rail("TopRail", -0.10, 0.10, 0.095, metal)
        body.append(profile("Heatshield", [(0.2, 0.01), (0.55, 0.012), (0.55, 0.07), (0.2, 0.072)], 0.05, dark))
        slots(body[-1], 0.23, 0.53, 0.041, 9, 0.022, 0.03, 0.07)
        body.append(cyl("Barrel", 0.2, 0.72, 0.013, dark, u=0.04))
        body.append(cyl("GasTube", 0.25, 0.6, 0.008, dark, u=0.012))
        body.append(cyl("Muzzle", 0.72, 0.78, 0.017, dark, u=0.04))
        slots(body[-1], 0.73, 0.775, 0.04, 4, 0.006, 0.04, 0.04)
        S["Muzzle"] = (0.78, 0.04, 0)
        body.append(profile("Grip", [(-0.012, -0.01), (0.03, -0.01), (0.008, -0.115), (-0.03, -0.12), (-0.04, -0.11)], 0.03, poly, bevel=0.003, segs=3))
        body.append(profile("Guard", [(-0.005, -0.016), (0.08, -0.016), (0.08, -0.036), (0.0, -0.04)], 0.012, metal))
        slots(body[-1], 0.006, 0.075, -0.026, 1, 0.065, 0.01, 0.03)
        body.append(box("Trigger", 0.018, 0.026, -0.036, -0.01, 0.006, metal, 0.0008))
        body.append(profile("Stock", [(-0.48, 0.07), (-0.30, 0.065), (-0.14, 0.06), (-0.14, 0.0), (-0.2, -0.035), (-0.33, -0.05), (-0.48, -0.09)], 0.046, poly, bevel=0.006, segs=4, taper=lambda f, u: 1.0 - 0.22 * max(0.0, (u - 0.02) / 0.05)))
        body.append(box("ButtPad", -0.495, -0.478, -0.095, 0.075, 0.05, M("polymer", col=(0.02, 0.02, 0.02), rough=0.8)))
        body.append(cyl("CarryHandle", 0.25, 0.37, 0.007, metal, u=0.11))
        for ff in (0.255, 0.365): body.append(box("HandlePost", ff - 0.006, ff + 0.006, 0.07, 0.112, 0.012, metal))
        # bipod legs folded under the barrel
        for xs in (-0.012, 0.012): body.append(cyl("BipodLeg", 0.32, 0.58, 0.006, metal, u=-0.005, x=xs))
        mag.append(profile("AmmoBox", [(0.02, -0.01), (0.15, -0.01), (0.15, -0.14), (0.02, -0.14)], 0.07, M("metal", col=(0.12, 0.13, 0.09), rough=0.6, wear=0.4), bevel=0.003))
        mag[-1].location.x = 0.045
        S["MagWell"] = (0.08, -0.01, 0.04)
        bolt.append(box("ChargingHandle", 0.1, 0.13, 0.03, 0.045, 0.075, metal))
        body.append(box("RearSight", -0.09, -0.07, 0.095, 0.115, 0.03, metal)); body.append(box("FrontPost", 0.68, 0.69, 0.05, 0.085, 0.006, metal))
        S["Sight"] = (-0.14, 0.11, 0)
        S["Grip_R"] = (0.0, -0.055, 0); S["Grip_L"] = (0.20, -0.005, 0); S["Eject"] = (0.05, 0.03, -0.026)
    elif wid == "SG12":
        wood = M("wood")
        body.append(profile("Receiver", [(-0.10, -0.005), (0.17, -0.005), (0.17, 0.055), (-0.06, 0.06), (-0.10, 0.05)], 0.032, metal))
        slots(body[-1], 0.02, 0.10, 0.03, 1, 0.07, 0.022, 0.012, x=-0.016)
        body.append(cyl("Barrel", 0.17, 0.62, 0.012, dark, u=0.04))
        body.append(cyl("TubeMag", 0.17, 0.56, 0.011, dark, u=0.012))
        body.append(cyl("TubeCap", 0.56, 0.585, 0.012, dark, u=0.012))
        body.append(cyl("Bead", 0.605, 0.612, 0.0025, M("brass"), u=0.055))
        S["Muzzle"] = (0.62, 0.04, 0)
        body.append(profile("Stock", [(-0.10, 0.05), (-0.42, 0.045), (-0.43, -0.10), (-0.40, -0.11), (-0.16, -0.05), (-0.06, -0.06), (-0.045, -0.005)], 0.042, wood, bevel=0.004, segs=3))
        body.append(box("ButtPad", -0.445, -0.425, -0.11, 0.05, 0.045, M("polymer", col=(0.02, 0.02, 0.02), rough=0.8)))
        body.append(profile("Guard", [(-0.005, -0.005), (0.07, -0.005), (0.07, -0.028), (0.0, -0.032)], 0.012, metal))
        slots(body[-1], 0.006, 0.065, -0.017, 1, 0.055, 0.01, 0.03)
        body.append(box("Trigger", 0.018, 0.026, -0.026, 0.0, 0.006, metal, 0.0008))
        pump = profile("Pump", [(0.18, -0.012), (0.34, -0.012), (0.34, 0.036), (0.18, 0.036)], 0.05, wood, bevel=0.005, segs=3)
        for i in range(6): slots(pump, 0.20, 0.32, -0.012 + 0.008 * i, 6, 0.012, 0.003, 0.06)
        bolt.append(pump)
        mag.append(cyl("Shell", 0.0, 0.07, 0.0095, M("polymer", col=(0.35, 0.05, 0.04), rough=0.5), u=0.0))
        mag.append(cyl("ShellBase", -0.012, 0.0, 0.0105, M("brass"), u=0.0))
        S["MagWell"] = (0.07, -0.01, 0)
        body.append(cyl("RearSight", -0.06, -0.04, 0.003, metal, u=0.062))
        S["Sight"] = (-0.12, 0.058, 0)
        S["Grip_R"] = (-0.05, -0.04, 0); S["Grip_L"] = (0.26, 0.01, 0); S["Eject"] = (0.06, 0.03, -0.016)
    return body, mag, bolt, S

body, mag, bolt, SPTS = build(WID)
mag += MAG_EXTRA
if not body: raise SystemExit(f"unknown weapon {WID}")

# ------------------------------------------------------------------ apply modifiers, join, UV, bake
def apply_all(o):
    bpy.context.view_layer.objects.active = o
    for o2 in bpy.context.view_layer.objects: o2.select_set(False)
    o.select_set(True)
    for md in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=md.name)
def join(objs, name):
    for o in objs: apply_all(o)
    for o2 in bpy.context.view_layer.objects: o2.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name
    return o
B = join(body, f"{WID}_LOD0")
MG = join(mag, f"{WID}_Mag") if mag else None
BO = join(bolt, f"{WID}_Bolt") if bolt else None
parts = [x for x in (B, MG, BO) if x]
# one UV atlas for every part (separate objects share the baked material)
for o2 in bpy.context.view_layer.objects: o2.select_set(False)
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = B
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.006, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.004)
bpy.ops.object.mode_set(mode='OBJECT')
tris = sum(len(p.vertices) - 2 for o in parts for p in o.data.polygons)
print("TRIS", WID, tris, {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts})

final_mat = bpy.data.materials.new(f"M_{WID}"); final_mat.use_nodes = True
if BAKE:
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 16; scn.cycles.use_denoising = False
    imgs = {}
    def img(n, cs='sRGB'):
        i = bpy.data.images.new(f"T_{WID}_{n}", TEX, TEX, alpha=False, float_buffer=False); i.colorspace_settings.name = cs; imgs[n] = i; return i
    def target(i):
        for o in parts:
            for s in o.material_slots:
                nt = s.material.node_tree
                for n in [n for n in nt.nodes if n.name == "BAKE_T"]: nt.nodes.remove(n)
                t = nt.nodes.new("ShaderNodeTexImage"); t.name = "BAKE_T"; t.image = i; nt.nodes.active = t
    for o2 in bpy.context.view_layer.objects: o2.select_set(False)
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = B
    target(img("BaseColor")); scn.render.bake.use_pass_direct = False; scn.render.bake.use_pass_indirect = False; scn.render.bake.use_pass_color = True
    scn.render.bake.margin = 6
    bpy.ops.object.bake(type='DIFFUSE')
    target(img("Roughness", 'Non-Color')); bpy.ops.object.bake(type='ROUGHNESS')
    target(img("Normal", 'Non-Color')); bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
    scn.cycles.samples = 32
    target(img("AO", 'Non-Color')); bpy.ops.object.bake(type='AO')
    # metallic -> route Metallic input into Emission for an EMIT bake
    scn.cycles.samples = 1
    saved = []
    for m in {s.material for o in parts for s in o.material_slots}:
        nt = m.node_tree; b = nt.nodes["Principled BSDF"]
        src = b.inputs["Metallic"].links[0].from_socket if b.inputs["Metallic"].is_linked else None
        em = nt.nodes.new("ShaderNodeEmission"); out = nt.nodes["Material Output"]
        if src: nt.links.new(src, em.inputs["Color"])
        else: em.inputs["Color"].default_value = (b.inputs["Metallic"].default_value,) * 3 + (1,)
        old = out.inputs["Surface"].links[0].from_socket; nt.links.new(em.outputs[0], out.inputs["Surface"]); saved.append((nt, old, out))
    target(img("Metallic", 'Non-Color')); bpy.ops.object.bake(type='EMIT')
    for nt, old, out in saved: nt.links.new(old, out.inputs["Surface"])
    import numpy as np
    def arr(i): return np.array(i.pixels[:], dtype=np.float32).reshape(TEX, TEX, 4)
    bc, ao, ro, me = arr(imgs["BaseColor"]), arr(imgs["AO"]), arr(imgs["Roughness"]), arr(imgs["Metallic"])
    # base colour with a touch of baked AO (cavities), metallic/smoothness packed for URP Lit
    bcao = bc.copy(); bcao[..., :3] *= (0.38 + 0.62 * ao[..., :1])
    ms = np.zeros_like(bc); ms[..., 0] = me[..., 0]; ms[..., 1] = ao[..., 0]; ms[..., 3] = 1.0 - ro[..., 0]
    def write(name, data, cs='sRGB'):
        i = bpy.data.images.new(name, TEX, TEX, alpha=True); i.colorspace_settings.name = cs
        i.pixels[:] = data.ravel(); i.filepath_raw = os.path.join(OUT, name + ".png"); i.file_format = 'PNG'; i.save()
        return i
    t_bc = write(f"T_{WID}_BaseColor", bcao)   # converted to .jpg by post_process_weapons() below
    t_ms = write(f"T_{WID}_MetalSmooth", ms, 'Non-Color')
    imgs["Normal"].filepath_raw = os.path.join(OUT, f"T_{WID}_Normal.png"); imgs["Normal"].file_format = 'PNG'; imgs["Normal"].save()
    nt = final_mat.node_tree; b = nt.nodes["Principled BSDF"]
    tb = nt.nodes.new("ShaderNodeTexImage"); tb.image = t_bc; nt.links.new(tb.outputs["Color"], b.inputs["Base Color"])
    tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = imgs["Normal"]; nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    tm = nt.nodes.new("ShaderNodeTexImage"); tm.image = t_ms; sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tm.outputs["Color"], sep.inputs["Color"]); nt.links.new(sep.outputs["Red"], b.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
    nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
for o in parts:
    o.data.materials.clear(); o.data.materials.append(final_mat)

# ------------------------------------------------------------------ LODs + attach points + export
lods = [B]
for i, r in ((1, 0.45), (2, 0.15)):
    l = B.copy(); l.data = B.data.copy(); scn.collection.objects.link(l); l.name = f"{WID}_LOD{i}"; l.data.name = l.name
    d = l.modifiers.new("Dec", 'DECIMATE'); d.ratio = r; apply_all(l); lods.append(l)
root = bpy.data.objects.new(WID, None); scn.collection.objects.link(root)
for o in lods + [x for x in (MG, BO) if x]: o.parent = root
for n, (f, u, x) in SPTS.items():
    e = empty(n, f, u, x); e.parent = root
for o in lods: print("LOD", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons))
if PREVIEW:
    for l in lods[1:]: l.hide_render = True
    scn.render.engine = 'CYCLES'; scn.cycles.samples = 24; scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 1100, 460
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.65, 0.7, 1)
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 3.5; sun.rotation_euler = (0.9, 0.1, 0.9); scn.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.lens = 85
    import mathutils
    mn = Vector((1e9,) * 3); mx = -mn
    for o in [B] + [x for x in (MG, BO) if x]:
        for c in o.bound_box:
            v = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    ctr = (mn + mx) / 2; L = (mx - mn).length
    cam.location = ctr + Vector((-1.0, -0.25, 0.25)).normalized() * L * 3.1
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scn.render.filepath = PREVIEW; bpy.ops.render.render(write_still=True)
for o2 in bpy.context.view_layer.objects: o2.select_set(False)
for o in [root] + list(root.children): o.select_set(True)
bpy.context.view_layer.objects.active = root
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"{WID}.fbx"), use_selection=True, object_types={'EMPTY', 'MESH'},
                         apply_scale_options='FBX_SCALE_ALL', bake_anim=False, path_mode='STRIP', mesh_smooth_type='OFF')
# repo size: albedo as JPEG, PNGs re-encoded
try:
    from PIL import Image
    pth = os.path.join(OUT, f"T_{WID}_BaseColor.png")
    if os.path.exists(pth): Image.open(pth).convert("RGB").save(pth[:-4] + ".jpg", quality=93); os.remove(pth)
except ImportError:
    pass
print("EXPORTED", WID)
