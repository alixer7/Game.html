# Builds the footballer character + animation library for Godot.
#
#   python(bpy 5.3) tools/blender/build_characters.py -- <out_dir> [options]
#
# Sources (all permissively licensed, see ASSET_LICENSES.md):
#   * Microsoft Rocketbox Avatar Library (MIT): Sports_Male_02 / Sports_Male_03
#     meshes + textures, mocap locomotion / idle / cheer clips.
#   * Gameplay Football animation set (Unlicense, from google-research/football):
#     ~290 hand-keyed football actions (passes, shots, headers, traps, tackles,
#     slides, goalkeeper saves, throw-ins, falls, celebrations).
#
# Output:
#   footballer.glb      skinned meshes (Body, Head_A, Head_B, Hair_B) on one skeleton
#   football_anims.glb  the same skeleton + every animation (one glTF animation each)
#   anim_meta.json      per-clip metadata (duration, ball contact time / position,
#                       ball direction, root motion summary, foot, type ...)
#
# Coordinate notes: Blender armature space == world (Z up, the character faces -Y).
# The glTF exporter converts this to Y up with the character facing +Z.
# A "Root" bone (on the ground, under the pelvis) carries root motion (XY + yaw).

import bpy, sys, os, re, math, json, glob, time
from mathutils import Matrix, Vector, Quaternion

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = ARGS[0] if ARGS else '/tmp/fb_out'
OPTS = set(ARGS[1:])
ROCKET = os.environ.get('ROCKETBOX', '/home/user/assets_src/rocketbox/Assets')
GFOOT = os.environ.get('GFOOTBALL', '/home/user/assets_src/gfootball/third_party/gfootball_engine/data/media/animations')
FPS = 50
os.makedirs(OUT, exist_ok=True)

AV_A = ROCKET + '/Avatars/Professions/Sports_Male_02/Export/Sports_Male_02.fbx'
AV_B = ROCKET + '/Avatars/Professions/Sports_Male_03/Export/Sports_Male_03.fbx'


def log(*a):
    print('[build]', *a, flush=True)


def clean_name(n):
    n = n.replace('Bip01 ', '')
    n = re.sub(r'^L ', 'L_', n)
    n = re.sub(r'^R ', 'R_', n)
    return n.replace(' ', '_')


def import_fbx(path, anim=False):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path, use_anim=anim, automatic_bone_orientation=False)
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == 'ARMATURE')
    meshes = [o for o in new if o.type == 'MESH']
    empties = [o for o in new if o.type == 'EMPTY']
    return arm, meshes, empties


def select_only(objs, active=None):
    bpy.ops.object.mode_set(mode='OBJECT') if bpy.context.object and bpy.context.object.mode != 'OBJECT' else None
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]


def bake_object_transforms(arm, meshes, empties):
    for e in empties:
        bpy.data.objects.remove(e, do_unlink=True)
    for m in meshes:
        select_only([m])
        bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    select_only([arm])
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for m in meshes:
        select_only([m])
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        m.parent = arm
        m.matrix_parent_inverse = Matrix.Identity(4)
        for mod in m.modifiers:
            if mod.type == 'ARMATURE':
                mod.object = arm


def rename_bones(arm, meshes):
    for b in arm.data.bones:
        b.name = clean_name(b.name)
    for m in meshes:
        for vg in m.vertex_groups:
            vg.name = clean_name(vg.name)


# ---------------------------------------------------------------------------
# Base character
# ---------------------------------------------------------------------------

def build_base():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    arm, meshes, empties = import_fbx(AV_A)
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)
    bake_object_transforms(arm, meshes, empties)
    rename_bones(arm, meshes)
    arm.name = 'Armature'
    arm.data.name = 'Armature'
    # Root bone on the ground, pointing up (identity rest orientation in glTF space).
    select_only([arm])
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.data.edit_bones
    root = eb.new('Root')
    root.head = (0, 0, 0)
    root.tail = (0, 0, 0.25)
    root.roll = 0
    eb['Pelvis'].parent = root
    eb['Pelvis'].use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    body = meshes[0]
    body.name = 'FootballerA'
    return arm, body


def rebind_onto(base_arm, src_path, tag):
    """Imports another Rocketbox avatar and re-binds its mesh to the base skeleton
    (its bones are posed onto the base rest pose, the deformation is applied)."""
    arm, meshes, empties = import_fbx(src_path)
    for a in list(bpy.data.actions):
        if a.users == 0 or True:
            pass
    bake_object_transforms(arm, meshes, empties)
    # pose source bones onto base rest
    P = {}
    maxdiff = 0.0
    for b in arm.data.bones:  # bones are in hierarchy order (parents first)
        cn = clean_name(b.name)
        if cn in base_arm.data.bones:
            tgt = base_arm.data.bones[cn].matrix_local.copy()
            d = b.matrix_local.to_quaternion().rotation_difference(tgt.to_quaternion()).angle
            d = min(d, 2 * math.pi - d)
            maxdiff = max(maxdiff, math.degrees(d))
            P[b.name] = tgt
        else:
            par = P[b.parent.name] if b.parent else Matrix.Identity(4)
            rel = (b.parent.matrix_local.inverted() @ b.matrix_local) if b.parent else b.matrix_local
            P[b.name] = par @ rel
    for b in arm.data.bones:
        pb = arm.pose.bones[b.name]
        if b.parent:
            rel = b.parent.matrix_local.inverted() @ b.matrix_local
            basis = rel.inverted() @ P[b.parent.name].inverted() @ P[b.name]
        else:
            basis = b.matrix_local.inverted() @ P[b.name]
        pb.matrix_basis = basis
    bpy.context.view_layer.update()
    log('rebind', tag, 'max bone axis difference vs base (deg): %.2f' % maxdiff)
    out = []
    for m in meshes:
        select_only([m])
        for mod in list(m.modifiers):
            if mod.type == 'ARMATURE':
                bpy.ops.object.modifier_apply(modifier=mod.name)
        for vg in m.vertex_groups:
            vg.name = clean_name(vg.name)
        mod = m.modifiers.new('Armature', 'ARMATURE')
        mod.object = base_arm
        m.parent = base_arm
        m.matrix_parent_inverse = Matrix.Identity(4)
        m.name = 'Footballer' + tag
        out.append(m)
    bpy.data.objects.remove(arm, do_unlink=True)
    return out


def split_by_material(obj, names):
    """Separates obj by material; returns dict material-substring -> object."""
    select_only([obj])
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='MATERIAL')
    bpy.ops.object.mode_set(mode='OBJECT')
    parts = [o for o in bpy.context.selected_objects]
    res = {}
    for p in parts:
        mat = p.data.materials[p.data.polygons[0].material_index].name if len(p.data.polygons) else ''
        for key, nm in names.items():
            if key in mat:
                p.name = nm
                p.data.name = nm
                res[key] = p
    return res


# ---------------------------------------------------------------------------
# Rest-pose helpers on the base armature
# ---------------------------------------------------------------------------

class Rig:
    def __init__(self, arm):
        self.arm = arm
        self.parent = {b.name: (b.parent.name if b.parent else None) for b in arm.data.bones}
        # topological order (parents first); 'Root' was added last but is the top bone
        order = []

        def visit(b):
            order.append(b.name)
            for c in b.children:
                visit(c)
        for b in arm.data.bones:
            if b.parent is None:
                visit(b)
        self.bones = order
        self.rest = {b.name: b.matrix_local.copy() for b in arm.data.bones}
        self.rest_rel = {}
        for b in arm.data.bones:
            if b.parent:
                self.rest_rel[b.name] = b.parent.matrix_local.inverted() @ b.matrix_local
            else:
                self.rest_rel[b.name] = b.matrix_local.copy()
        self.head = {b.name: b.head_local.copy() for b in arm.data.bones}

    def basis_from_pose(self, pose):
        """pose: name -> armature-space 4x4 for EVERY bone. returns name -> basis 4x4"""
        out = {}
        for n in self.bones:
            p = self.parent[n]
            if p:
                out[n] = self.rest_rel[n].inverted() @ pose[p].inverted() @ pose[n]
            else:
                out[n] = self.rest[n].inverted() @ pose[n]
        return out

    def fk(self, rot_world, root_pose, pelvis_pos):
        """rot_world: name -> desired armature-space rotation (Matrix 3x3) for driven bones.
        Bones without an entry keep their rest local rotation. root_pose: 4x4 of Root.
        pelvis_pos: armature-space Vector for the pelvis head."""
        pose = {}
        for n in self.bones:
            p = self.parent[n]
            if n == 'Root':
                pose[n] = root_pose
                continue
            parent_pose = pose[p]
            # carried-along (rest local) transform
            carried = parent_pose @ self.rest_rel[n]
            if n == 'Pelvis':
                loc = pelvis_pos
            else:
                loc = carried.translation
            rot = rot_world.get(n)
            if rot is None:
                rot = carried.to_3x3().normalized()
            m = rot.to_4x4()
            m.translation = loc
            pose[n] = m
        return pose


# ---------------------------------------------------------------------------
# gfootball animation source
# ---------------------------------------------------------------------------

GF_PARENT = {'body': 'player', 'middle': 'body', 'neck': 'middle',
             'left_shoulder': 'middle', 'left_elbow': 'left_shoulder',
             'right_shoulder': 'middle', 'right_elbow': 'right_shoulder',
             'left_thigh': 'body', 'left_knee': 'left_thigh', 'left_ankle': 'left_knee',
             'right_thigh': 'body', 'right_knee': 'right_thigh', 'right_ankle': 'right_knee'}
GF_ORDER = ['body', 'middle', 'neck', 'left_shoulder', 'left_elbow', 'right_shoulder', 'right_elbow',
            'left_thigh', 'left_knee', 'left_ankle', 'right_thigh', 'right_knee', 'right_ankle']
GF_OFF = {'body': (0, 0, 0.96), 'middle': (0, 0, 0.15), 'neck': (0, -0.03, 0.5),
          'left_shoulder': (0.16, -0.01, 0.48), 'left_elbow': (-0.01, 0, -0.33),
          'right_shoulder': (-0.16, -0.01, 0.48), 'right_elbow': (0.01, 0, -0.33),
          'left_thigh': (0.087, 0, -0.01), 'left_knee': (0, 0, -0.42), 'left_ankle': (0, -0.04, -0.44),
          'right_thigh': (-0.087, 0, -0.01), 'right_knee': (0, 0, -0.42), 'right_ankle': (0, -0.04, -0.44)}
# sole sample points in the ankle frame (heel, ball of foot, toe tip)
GF_SOLE = [Vector((0, 0.09, -0.114)), Vector((0, -0.10, -0.114)), Vector((0, -0.16, -0.10))]


def parse_gf(path):
    txt = open(path).read()
    meta = {}
    for m in re.finditer(r'<(\w+)>\s*(.*?)\s*</\1>', txt, re.S):
        meta[m.group(1)] = m.group(2).strip()
    nodes = {}
    touch = None
    for ln in txt.splitlines():
        ln = ln.strip()
        if not ln or ln.startswith('<') or ',' not in ln:
            continue
        parts = [p.strip() for p in ln.split(',')]
        name = parts[0]
        if name != 'extension' and name != 'player' and name not in GF_PARENT:
            continue  # metadata value lines (e.g. direction vectors) also contain commas
        if name == 'extension':
            if parts[1] == 'football':
                touch = (int(parts[2]), float(parts[3]), float(parts[4]), float(parts[5]))
            continue
        vals = parts[1:]
        keys = []
        if name == 'player':
            for i in range(0, len(vals) - 3, 4):
                keys.append((int(vals[i]), Vector((float(vals[i + 1]), float(vals[i + 2]), float(vals[i + 3])))))
        else:
            for i in range(0, len(vals) - 4, 5):
                x, y, z, w = (float(v) for v in vals[i + 1:i + 5])
                keys.append((int(vals[i]), Quaternion((w, x, y, z)).normalized()))
        nodes[name] = keys
    return nodes, meta, touch


def mirror_gf(nodes, meta, touch):
    out = {}
    for n, keys in nodes.items():
        if n.startswith('left_'):
            src = nodes['right_' + n[5:]]
        elif n.startswith('right_'):
            src = nodes['left_' + n[6:]]
        else:
            src = keys
        if n == 'player':
            out[n] = [(f, Vector((-v.x, v.y, v.z))) for f, v in src]
        else:
            out[n] = [(f, Quaternion((q.w, q.x, -q.y, -q.z))) for f, q in src]
    m2 = dict(meta)
    for k in ('balldirection', 'incomingballdirection', 'bumpdirection'):
        if k in m2:
            v = [float(x) for x in m2[k].split(',')]
            m2[k] = '%f,%f,%f' % (-v[0], v[1], v[2])
    t2 = (touch[0], -touch[1], touch[2], touch[3]) if touch else None
    return out, m2, t2


def gf_sample(keys, f):
    if f <= keys[0][0]:
        return keys[0][1]
    if f >= keys[-1][0]:
        return keys[-1][1]
    for i in range(len(keys) - 1):
        f0, v0 = keys[i]
        f1, v1 = keys[i + 1]
        if f0 <= f <= f1:
            t = (f - f0) / max(1e-9, (f1 - f0))
            if isinstance(v0, Quaternion):
                return v0.slerp(v1, t)
            return v0.lerp(v1, t)
    return keys[-1][1]


def gf_world(nodes, f):
    """returns name -> 4x4 world matrix of the source skeleton at frame f (100 fps)"""
    W = {'player': Matrix.Translation(gf_sample(nodes['player'], f))}
    for n in GF_ORDER:
        q = gf_sample(nodes[n], f) if n in nodes else Quaternion()
        W[n] = W[GF_PARENT[n]] @ Matrix.Translation(GF_OFF[n]) @ q.to_matrix().to_4x4()
    return W


def heading_of(m3):
    """yaw (radians, around +Z) of a frame whose 'forward' is -Y"""
    f = m3 @ Vector((0, -1, 0))
    return math.atan2(f.x, -f.y)  # 0 when facing -Y, positive = turned left (CCW from above)


def unwrap(angles):
    out = [angles[0]]
    for a in angles[1:]:
        d = a - out[-1]
        while d > math.pi:
            d -= 2 * math.pi
        while d < -math.pi:
            d += 2 * math.pi
        out.append(out[-1] + d)
    return out


def root_curve(times, positions, yaws, hz=25):
    """[t, x, z, yaw] samples in Godot model space (x = left, z = forward, yaw = turn left)."""
    out = []
    step = max(1, int(round(FPS / hz)))
    idx = list(range(0, len(times), step))
    if idx[-1] != len(times) - 1:
        idx.append(len(times) - 1)
    for i in idx:
        p = positions[i]
        out.append([round(times[i], 4), round(p.x, 4), round(-p.y, 4), round(yaws[i], 4)])
    return out


def smooth(vals, win):
    if win <= 1:
        return list(vals)
    n = len(vals)
    out = []
    h = win // 2
    for i in range(n):
        a = max(0, i - h)
        b = min(n, i + h + 1)
        out.append(sum(vals[a:b]) / (b - a))
    return out


class Retargeter:
    def __init__(self, rig):
        self.rig = rig
        R = {n: rig.rest[n].to_3x3().normalized() for n in rig.bones}
        H = rig.head
        M = dict(R)

        def swing(a, b):
            return a.normalized().rotation_difference(b.normalized()).to_matrix()

        for side, gside in (('L', 'left'), ('R', 'right')):
            # arms: hang straight down like the gfootball identity pose
            up = H[side + '_Forearm'] - H[side + '_UpperArm']
            fo = H[side + '_Hand'] - H[side + '_Forearm']
            s1 = swing(up, Vector(GF_OFF[gside + '_elbow']))
            M[side + '_UpperArm'] = s1 @ R[side + '_UpperArm']
            s2 = swing(s1 @ fo, Vector((0, 0, -1)))
            M[side + '_Forearm'] = s2 @ s1 @ R[side + '_Forearm']
            M[side + '_Hand'] = s2 @ s1 @ R[side + '_Hand']
            # legs
            th = H[side + '_Calf'] - H[side + '_Thigh']
            ca = H[side + '_Foot'] - H[side + '_Calf']
            s3 = swing(th, Vector(GF_OFF[gside + '_knee']))
            M[side + '_Thigh'] = s3 @ R[side + '_Thigh']
            s4 = swing(s3 @ ca, Vector(GF_OFF[gside + '_ankle']))
            M[side + '_Calf'] = s4 @ s3 @ R[side + '_Calf']
            # feet / toes keep their flat rest orientation
        self.M = M
        # proportions
        leg_t = (H['L_Thigh'] - H['L_Calf']).length + (H['L_Calf'] - H['L_Foot']).length
        leg_s = Vector(GF_OFF['left_knee']).length + Vector(GF_OFF['left_ankle']).length
        self.k = leg_t / leg_s
        # target sole points in the foot rest frame
        self.sole = {}
        for side in ('L', 'R'):
            fr = rig.rest[side + '_Foot']
            toe = H[side + '_Toe0']
            ank = H[side + '_Foot']
            pts = [Vector((ank.x, ank.y + 0.055, 0.0)), Vector((toe.x, toe.y, 0.0)),
                   Vector((toe.x, toe.y - 0.075, 0.01))]
            self.sole[side] = [fr.inverted() @ p for p in pts]
        log('retarget scale k=%.3f' % self.k)

    # source node -> list of (target bone, mode)
    def target_rotations(self, W, q_local):
        M = self.M
        Rw = {n: W[n].to_3x3().normalized() for n in W}
        I = Quaternion()
        qm = q_local['middle']
        qn = q_local['neck']
        rot = {}
        rot['Pelvis'] = Rw['body'] @ M['Pelvis']
        rot['Spine'] = Rw['body'] @ I.slerp(qm, 0.33).to_matrix() @ M['Spine']
        rot['Spine1'] = Rw['body'] @ I.slerp(qm, 0.66).to_matrix() @ M['Spine1']
        rot['Spine2'] = Rw['middle'] @ M['Spine2']
        rot['Neck'] = Rw['middle'] @ I.slerp(qn, 0.4).to_matrix() @ M['Neck']
        rot['Head'] = Rw['neck'] @ M['Head']
        for side, g in (('L', 'left'), ('R', 'right')):
            rot[side + '_Clavicle'] = Rw['middle'] @ M[side + '_Clavicle']
            rot[side + '_UpperArm'] = Rw[g + '_shoulder'] @ M[side + '_UpperArm']
            rot[side + '_Forearm'] = Rw[g + '_elbow'] @ M[side + '_Forearm']
            rot[side + '_Hand'] = Rw[g + '_elbow'] @ M[side + '_Hand']
            rot[side + '_Thigh'] = Rw[g + '_thigh'] @ M[side + '_Thigh']
            rot[side + '_Calf'] = Rw[g + '_knee'] @ M[side + '_Calf']
            rot[side + '_Foot'] = Rw[g + '_ankle'] @ M[side + '_Foot']
        return rot

    def sole_min(self, pose):
        z = 9.0
        for side in ('L', 'R'):
            fm = pose[side + '_Foot']
            for p in self.sole[side]:
                z = min(z, (fm @ p).z)
        return z

    def convert_gf(self, nodes, meta, touch, loop=False):
        """returns (frames list of basis dicts, info dict)"""
        last = max(k[-1][0] for k in nodes.values())
        n_out = int(math.floor(last * FPS / 100.0 + 1e-6)) + 1
        times = [i / FPS for i in range(n_out)]
        frames100 = [t * 100.0 for t in times]
        if frames100[-1] < last - 1e-6:
            frames100.append(float(last))
            times.append(last / 100.0)
        Ws = [gf_world(nodes, f) for f in frames100]
        # heading normalisation: rotate the clip so the (smoothed) body faces -Y at the start
        raw = unwrap([heading_of(W['body'].to_3x3()) for W in Ws])
        sm = smooth(raw, max(1, int(0.30 * FPS)))
        y0 = sm[0]
        if loop:
            # gait cycles: the mean body heading over the cycle faces forward
            y0 = sum(raw[:-1]) / max(1, len(raw) - 1)
            sm = [y0] * len(sm)
        p0 = Ws[0]['player'].translation.copy()
        p0.z = 0.0
        rotz = Matrix.Rotation(-y0, 4, 'Z')
        fix = rotz @ Matrix.Translation(-p0)
        Ws = [{n: fix @ m for n, m in W.items()} for W in Ws]
        heads = [h - y0 for h in sm]
        k = self.k
        rig = self.rig
        out = []
        root_track = []
        src_min = []
        for i, W in enumerate(Ws):
            # local quaternions needed for spine / neck distribution
            q_local = {}
            for n in ('middle', 'neck'):
                q_local[n] = (W[GF_PARENT[n]].to_3x3().inverted() @ W[n].to_3x3()).to_quaternion()
            rot = self.target_rotations(W, q_local)
            pp = W['player'].translation
            root_pos = Vector((pp.x * k, pp.y * k, 0.0))
            root_pose = Matrix.Translation(root_pos) @ Matrix.Rotation(heads[i], 4, 'Z') @ rig.rest['Root']
            bpos = W['body'].translation
            pelvis = Vector((bpos.x * k, bpos.y * k, bpos.z * k))
            pose = rig.fk(rot, root_pose, pelvis)
            # ground contact matching
            smin = 9.0
            for g in ('left', 'right'):
                for p in GF_SOLE:
                    smin = min(smin, (W[g + '_ankle'] @ p).z)
            tmin = self.sole_min(pose)
            src_min.append(smin)
            out.append([rot, root_pose, pelvis, tmin, smin])
            root_track.append((root_pos, heads[i]))
        # per-frame vertical correction (lightly smoothed): on the ground the lowest
        # sole is pinned to z=0, airborne clearance is kept (scaled)
        dz = [max(0.0, o[4] - 0.01) * k - o[3] for o in out]
        dz = smooth(dz, 3)
        frames = []
        for i, (rot, root_pose, pelvis, tmin, smin) in enumerate(out):
            pel = pelvis + Vector((0, 0, dz[i]))
            pose = rig.fk(rot, root_pose, pel)
            frames.append(rig.basis_from_pose(pose))
        # metadata
        dur = times[-1]
        info = {'src': 'gfootball', 'duration': round(dur, 4), 'type': meta.get('type', '')}
        for key in ('balldirection', 'incomingballdirection', 'bumpdirection'):
            if key in meta:
                v = Vector([float(x) for x in meta[key].split(',')])
                v = rotz.to_3x3() @ v
                # convert to Godot model space: x stays (character left = +x), forward -Y -> +Z
                info[key] = [round(v.x, 4), round(v.z, 4), round(-v.y, 4)]
        for key in ('outgoing_special_state', 'incoming_special_state', 'outgoing_retain_state',
                    'incoming_retain_state', 'triptype', 'lastditch', 'baseanim', 'steps',
                    'touch_maxpowerfactor', 'touch_difficultyfactor', 'specialvar1', 'specialvar2'):
            if key in meta:
                info[key] = meta[key]
        if touch:
            tf, tx, ty, tz = touch
            tp = fix @ Vector((tx, ty, tz))
            info['contact_time'] = round(tf / 100.0, 4)
            # Godot model space (x = left, y = up, z = forward)
            info['contact_pos'] = [round(tp.x * k, 4), round(tz, 4), round(-tp.y * k, 4)]
        # root motion summary in Godot model space
        def g(v):
            return [round(v.x, 4), round(v.z, 4), round(-v.y, 4)]
        info['root_end'] = g(root_track[-1][0])
        info['root_yaw_end'] = round(root_track[-1][1], 4)
        n = len(root_track)
        a = min(n - 1, max(1, int(0.08 * FPS)))
        vin = (root_track[a][0] - root_track[0][0]) / times[a]
        vout = (root_track[-1][0] - root_track[-1 - a][0]) / (times[-1] - times[-1 - a])
        info['speed_in'] = round(vin.length, 3)
        info['speed_out'] = round(vout.length, 3)
        info['fps'] = FPS
        info['root_curve'] = root_curve(times, [r[0] for r in root_track], [r[1] for r in root_track])
        return frames, times, info


# ---------------------------------------------------------------------------
# Gait loops from the gfootball single-step templates
# ---------------------------------------------------------------------------
# Each template is one step (right foot swinging) with the body turned 0/45/135
# degrees from the running direction. A loop = step A + mirrored step B, with
# both seams blended so the cycle is continuous, then made in-place.

GF_LOOPS = [
    ('dribble', 'dribbleD000', 'dribbleD000'),
    ('dribble', 'dribbleD045', 'dribbleD045_left'),
    ('dribble', 'dribbleD045_left', 'dribbleD045'),
    ('dribble', 'dribbleD135', 'dribbleD135_left'),
    ('dribble', 'dribbleD135_left', 'dribbleD135'),
    ('jog', 'walkD000', 'walkD000'),
    ('jog', 'walkD045', 'walkD045_left'),
    ('jog', 'walkD045_left', 'walkD045'),
    ('sprint', 'sprintD000', 'sprintD000'),
]


def gf_dense(nodes):
    last = max(k[-1][0] for k in nodes.values())
    first = min(k[0][0] for k in nodes.values())
    fr = list(range(int(first), int(last) + 1))
    return {n: [(f - first, gf_sample(k, f)) for f in fr] for n, k in nodes.items()}, last - first


def _seam_blend(qa, qb, n=8):
    """blend the end of list qa into the start of list qb (both quaternion lists, in place)"""
    d = qb[0] @ qa[-1].inverted()
    if d.w < 0:
        d.negate()
    I = Quaternion()
    dinv = d.inverted()
    for i in range(n):
        w = (i + 1) / n
        w = w * w * (3 - 2 * w)
        ia = len(qa) - n + i
        qa[ia] = I.slerp(d, 0.5 * w) @ qa[ia]
        jb = n - 1 - i
        qb[jb] = I.slerp(dinv, 0.5 * w) @ qb[jb]


def gf_loop_nodes(a_nodes, b_nodes):
    A, la = gf_dense(a_nodes)
    B, lb = gf_dense(b_nodes)
    out = {}
    for n in A:
        if n == 'player':
            pa1 = A[n][-1][1]
            pb0 = B[n][0][1]
            out[n] = A[n][:-1] + [(la + f, pa1 + (v - pb0)) for f, v in B[n]]
            continue
        qa = [v.copy() for f, v in A[n]]
        qb = [v.copy() for f, v in B[n]]
        for lst in (qa, qb):
            for i in range(1, len(lst)):
                if lst[i].dot(lst[i - 1]) < 0:
                    lst[i].negate()
        _seam_blend(qa, qb)          # A end -> B start
        _seam_blend(qb, qa)          # B end -> A start (wrap-around)
        out[n] = [(A[n][i][0], qa[i]) for i in range(len(qa) - 1)] + \
                 [(la + B[n][i][0], qb[i]) for i in range(len(qb))]
    return out, la + lb


def gf_strike_index(nodes, n_frames_out):
    """output-frame index where the right foot is furthest ahead along the travel direction"""
    last = max(k[-1][0] for k in nodes.values())
    disp = nodes['player'][-1][1] - nodes['player'][0][1]
    disp.z = 0
    tdir = disp.normalized()
    best, bi = -9.0, 0
    for i in range(n_frames_out - 1):
        f = i * 100.0 / FPS
        if f > last:
            break
        W = gf_world(nodes, f)
        v = (W['right_ankle'].translation - W['body'].translation).dot(tdir)
        if v > best:
            best, bi = v, i
    return bi


def convert_gf_loop(rt, a_name, b_name):
    na, ma, _ = parse_gf(GFOOT + '/templates/%s.anim' % a_name)
    nb, mb, _ = parse_gf(GFOOT + '/templates/%s.anim' % b_name)
    nb, _, _ = mirror_gf(nb, mb, None)
    nodes, total = gf_loop_nodes(na, nb)
    frames, times, info = rt.convert_gf(nodes, {'type': 'loop'}, None, loop=True)
    ident = Matrix.Identity(4)
    for fd in frames:
        fd['Root'] = ident.copy()
    kk = gf_strike_index(nodes, len(frames))
    if kk > 0:
        frames = frames[kk:-1] + frames[0:kk + 1]
    re_ = info['root_end']
    dist = math.hypot(re_[0], re_[2])
    dur = times[-1]
    out = {'src': 'gfootball', 'type': 'loop', 'mode': 'loop', 'fps': FPS, 'duration': round(dur, 4),
           'speed': round(dist / dur, 3), 'stride': round(dist, 4),
           'move_dir': [round(re_[0] / dist, 4), 0.0, round(re_[2] / dist, 4)],
           'file': 'templates/%s + %s(mirrored)' % (a_name, b_name), 'phase_shift': kk}
    return frames, times, out


def gf_loop_name(kind, move_dir):
    ang = math.degrees(math.atan2(move_dir[0], move_dir[2]))  # + = towards the character's left
    if abs(ang) < 20:
        d = ''
    elif abs(ang) < 90:
        d = '_fl' if ang > 0 else '_fr'
    else:
        d = '_bl' if ang > 0 else '_br'
    return 'lp_%s%s' % (kind, d)


# ---------------------------------------------------------------------------
# Rocketbox mocap source
# ---------------------------------------------------------------------------

def convert_rocketbox(rig, path, mode):
    """mode: 'loop' (in place, average velocity removed), 'static' (in place), 'root'"""
    arm, meshes, empties = import_fbx(path, anim=True)
    for o in meshes + empties:
        bpy.data.objects.remove(o, do_unlink=True)
    act = arm.animation_data.action
    f0, f1 = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
    sc = bpy.context.scene
    src_fps = 30.0
    mw = arm.matrix_world
    mrot = mw.to_3x3().normalized()
    rest_w = {clean_name(b.name): (mrot @ b.matrix_local.to_3x3()).normalized() for b in arm.data.bones}
    samples = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        pw = {}
        for pb in arm.pose.bones:
            m = mw @ pb.matrix
            pw[clean_name(pb.name)] = (m.to_3x3().normalized(), m.translation.copy())
        samples.append(pw)
    bpy.data.objects.remove(arm, do_unlink=True)
    for a in list(bpy.data.actions):
        if a.users == 0:
            bpy.data.actions.remove(a)
    # resample 30 -> FPS
    dur = (f1 - f0) / src_fps
    n_out = int(round(dur * FPS)) + 1
    times = [min(dur, i / FPS) for i in range(n_out)]

    def at(t):
        x = t * src_fps
        i = min(len(samples) - 2, int(math.floor(x)))
        u = x - i
        a, b = samples[i], samples[i + 1]
        r = {}
        for n in a:
            qa = a[n][0].to_quaternion()
            qb = b[n][0].to_quaternion()
            r[n] = (qa.slerp(qb, u).to_matrix(), a[n][1].lerp(b[n][1], u))
        return r

    S = [at(t) for t in times]
    if mode == 'loop':
        # cyclic shift so the clip starts at the right-foot strike (right foot furthest forward)
        D = S[-1]['Pelvis'][1] - S[0]['Pelvis'][1]
        D.z = 0
        tdir = D.normalized() if D.length > 1e-4 else Vector((0, -1, 0))
        fwd_off = [(s_['R_Foot'][1] - s_['Pelvis'][1]).dot(tdir) for s_ in S[:-1]]
        kk = max(range(len(fwd_off)), key=lambda i: fwd_off[i])
        if kk > 0:
            def moved(s_, d):
                return {n: (v[0], v[1] + d) for n, v in s_.items()}
            S = S[kk:-1] + [moved(x, D) for x in S[0:kk + 1]]
            # times stay uniform: same count, same spacing
        log('loop phase shift', os.path.basename(path), kk)

    def head_from(s):
        right = s['R_Thigh'][1] - s['L_Thigh'][1]  # points to the character's right (-X at rest)
        fwd = Vector((0, 0, 1)).cross(right)
        # fwd for rest: right=(-1,0,0) -> (0,0,1)x(-1,0,0) = (0,-1,0)
        return math.atan2(fwd.x, -fwd.y)

    raw = unwrap([head_from(s) for s in S])
    sm = smooth(raw, max(1, int(0.5 * FPS)))
    y0 = sm[0]
    p0 = S[0]['Pelvis'][1].copy()
    p0.z = 0
    pend = S[-1]['Pelvis'][1].copy()
    pend.z = 0
    rotz = Matrix.Rotation(-y0, 3, 'Z')
    vel = (pend - p0) / max(1e-6, times[-1])
    frames = []
    root_track = []
    for i, s in enumerate(S):
        # copy local (parent-relative) rotations: both rigs are 3ds Max Bipeds with the
        # same bone axis conventions, so local rotations transfer directly.
        rot = {}
        for n in rig.bones:
            if n == 'Root' or n not in s:
                continue
            p = rig.parent[n]
            if n == 'Pelvis' or p not in s:
                rot[n] = rotz @ s[n][0]
            else:
                rot[n] = rot[p] @ (s[p][0].transposed() @ s[n][0])
        pel = rotz @ (s['Pelvis'][1] - p0)
        if mode in ('loop',):
            drift = rotz @ (vel * times[i])
            pel = pel - Vector((drift.x, drift.y, 0))
            root_pos = Vector((0, 0, 0))
            yaw = 0.0
        elif mode == 'static':
            root_pos = Vector((0, 0, 0))
            yaw = 0.0
        else:
            root_pos = Vector((pel.x, pel.y, 0))
            yaw = sm[i] - y0
        root_pose = Matrix.Translation(root_pos) @ Matrix.Rotation(yaw, 4, 'Z') @ rig.rest['Root']
        pose = rig.fk(rot, root_pose, Vector((pel.x, pel.y, pel.z)))
        frames.append(rig.basis_from_pose(pose))
        root_track.append((root_pos, yaw))
    v = rotz @ vel
    info = {'src': 'rocketbox', 'duration': round(times[-1], 4), 'type': 'mocap',
            'speed': round(Vector((v.x, v.y, 0)).length, 3), 'fps': FPS}
    if mode == 'loop':
        info['stride'] = round(info['speed'] * times[-1], 4)
    if mode == 'root':
        info['root_curve'] = root_curve(times, [r[0] for r in root_track], [r[1] for r in root_track])
    return frames, times, info


# ---------------------------------------------------------------------------
# Writing actions
# ---------------------------------------------------------------------------

ANIM_BONES = None


def write_action(arm, name, frames, times, loop=False):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    if arm.animation_data is None:
        arm.animation_data_create()
    arm.animation_data.action = act
    nkeys = len(frames)
    fr = [t * FPS + 1 for t in times]
    for bn in ANIM_BONES:
        pb = arm.pose.bones[bn]
        pb.rotation_mode = 'QUATERNION'
        quats = []
        locs = []
        prev = None
        for fd in frames:
            m = fd[bn]
            q = m.to_quaternion()
            if prev is not None and prev.dot(q) < 0:
                q.negate()
            prev = q
            quats.append(q)
            locs.append(m.translation)
        for idx in range(4):
            fc = act.fcurve_ensure_for_datablock(arm, 'pose.bones["%s"].rotation_quaternion' % bn, index=idx, group_name=bn)
            fc.keyframe_points.add(nkeys)
            co = []
            for f, q in zip(fr, quats):
                co += [f, q[idx]]
            fc.keyframe_points.foreach_set('co', co)
            fc.keyframe_points.foreach_set('interpolation', [1] * nkeys)  # LINEAR
            fc.update()
        if bn in ('Root', 'Pelvis'):
            for idx in range(3):
                fc = act.fcurve_ensure_for_datablock(arm, 'pose.bones["%s"].location' % bn, index=idx, group_name=bn)
                fc.keyframe_points.add(nkeys)
                co = []
                for f, l in zip(fr, locs):
                    co += [f, l[idx]]
                fc.keyframe_points.foreach_set('co', co)
                fc.keyframe_points.foreach_set('interpolation', [1] * nkeys)
                fc.update()
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = fr[-1]
    arm.animation_data.action = None
    return act


# ---------------------------------------------------------------------------
# Clip lists
# ---------------------------------------------------------------------------

def gf_clip_name(rel):
    n = rel[:-5].replace('/', '_')
    return 'gf_' + n


ROCKETBOX_CLIPS = [
    # (file, folder, mode, clip name)
    ('m_idle_neutral_01', 'static', 'static', 'rb_idle_01'),
    ('m_idle_neutral_02', 'static', 'static', 'rb_idle_02'),
    ('m_idle_breathe_01', 'static', 'static', 'rb_idle_breathe'),
    ('m_idle_look_around_01', 'static', 'static', 'rb_idle_look'),
    ('m_idle_shake_leg_01', 'static', 'static', 'rb_idle_shake_leg'),
    ('m_idle_stretch_arms_01', 'static', 'static', 'rb_idle_stretch'),
    ('m_idle_angry_01', 'static', 'static', 'rb_idle_angry'),
    ('m_walk_neutral_01', 'xy', 'loop', 'rb_walk'),
    ('m_walk_fast_01', 'xy', 'loop', 'rb_walk_fast'),
    ('m_run_slow_01', 'xy', 'loop', 'rb_jog'),
    ('m_run_neutral', 'xy', 'loop', 'rb_run'),
    ('m_run_fast_01', 'xy', 'loop', 'rb_sprint'),
    ('m_run_fast_02', 'xy', 'loop', 'rb_sprint2'),
    ('m_run_start', 'xy', 'root', 'rb_run_start'),
    ('m_run_stop', 'xy', 'root', 'rb_run_stop'),
    ('m_cheer_01', 'static', 'static', 'rb_cheer_01'),
    ('m_cheer_02', 'xy', 'static', 'rb_cheer_02'),
    ('m_cheer_03', 'static', 'static', 'rb_cheer_03'),
    ('m_cheer_04', 'static', 'static', 'rb_cheer_04'),
    ('m_cheer_05', 'static', 'static', 'rb_cheer_05'),
    ('m_claphands_01', 'static', 'static', 'rb_clap_01'),
    ('m_claphands_02', 'static', 'static', 'rb_clap_02'),
    ('m_turn_left_90', 'xyz', 'root', 'rb_turn_l90'),
    ('m_turn_right_90', 'xyz', 'root', 'rb_turn_r90'),
    ('m_turn_left_180', 'xyz', 'root', 'rb_turn_l180'),
    ('m_turn_right_180', 'xyz', 'root', 'rb_turn_r180'),
]


def main():
    global ANIM_BONES
    t0 = time.time()
    arm, body_a = build_base()
    parts_a = split_by_material(body_a, {'_body': 'Body', '_head': 'Head_A'})
    bmeshes = rebind_onto(arm, AV_B, 'B')
    parts_b = split_by_material(bmeshes[0], {'_body': 'Body_B', '_head': 'Head_B', '_opacity': 'Hair_B'})
    if 'Body_B' in parts_b.values() or '_body' in parts_b:
        bpy.data.objects.remove(parts_b['_body'], do_unlink=True)
    rig = Rig(arm)
    log('bones', len(rig.bones))
    # bones that animations drive (everything except face + fingers)
    face = re.compile(r'(Eye|Jaw|Lip|Tongue|Mouth|Masseter|Caninus|Cheek|Eyebrow|Nose|Upperlip|Finger)')
    ANIM_BONES = [b for b in rig.bones if not face.search(b)]
    log('animated bones', len(ANIM_BONES), ANIM_BONES)
    rt = Retargeter(rig)
    meta = {}
    sc = bpy.context.scene
    sc.render.fps = FPS

    # --- gfootball clips (+ mirrored) ---
    only = os.environ.get('ONLY')
    files = sorted(glob.glob(GFOOT + '/**/*.anim', recursive=True))
    files = [f for f in files if '/templates/' not in f or 'idle' not in f]
    count = 0
    for path in files:
        rel = os.path.relpath(path, GFOOT)
        if only and not re.search(only, rel):
            continue
        nodes, m, touch = parse_gf(path)
        base = gf_clip_name(rel)
        for mirrored in (False, True):
            if mirrored:
                nodes2, m2, t2 = mirror_gf(nodes, m, touch)
                name = base + '_M'
            else:
                nodes2, m2, t2 = nodes, m, touch
                name = base
            frames, times, info = rt.convert_gf(nodes2, m2, t2)
            info['mirrored'] = mirrored
            info['foot'] = 'left' if mirrored else 'right'
            info['file'] = rel
            write_action(arm, name, frames, times)
            meta[name] = info
            count += 1
    log('gfootball clips', count, '%.1fs' % (time.time() - t0))

    # --- gait loops from the step templates ---
    if not only or 'loop' in only:
        for kind, a_name, b_name in GF_LOOPS:
            frames, times, info = convert_gf_loop(rt, a_name, b_name)
            name = gf_loop_name(kind, info['move_dir'])
            if name in meta:
                log('duplicate loop name', name, a_name, b_name)
                continue
            write_action(arm, name, frames, times, loop=True)
            meta[name] = info
            log('loop', name, info['speed'], info['move_dir'], 'shift', info['phase_shift'])

    # --- Rocketbox mocap ---
    if not only:
        folders = {'static': 'all_animations_max_motextr_static', 'xy': 'all_animations_max_motextr_xy',
                   'xyz': 'all_animations_max_motextr_xyz'}
        for fname, folder, mode, name in ROCKETBOX_CLIPS:
            path = '%s/Animations/%s/%s.max.fbx' % (ROCKET, folders[folder], fname)
            if not os.path.exists(path):
                log('missing', path)
                continue
            frames, times, info = convert_rocketbox(rig, path, mode)
            info['mode'] = mode
            write_action(arm, name, frames, times, loop=(mode == 'loop'))
            meta[name] = info
        log('rocketbox clips done', '%.1fs' % (time.time() - t0))

    with open(os.path.join(OUT, 'anim_meta.json'), 'w') as fh:
        json.dump(meta, fh, indent=1, sort_keys=True)

    if 'noexport' in OPTS:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'debug.blend'))
        return
    # --- export ---
    # FBX imports reset the scene frame rate to 30: restore it (glTF uses it for key times)
    sc.render.fps = FPS
    sc.render.fps_base = 1.0
    for a in list(bpy.data.actions):
        if a.name not in meta:
            bpy.data.actions.remove(a)
    log('actions to export', len(bpy.data.actions))
    # 1) character meshes (no animation)
    mesh_objs = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in mesh_objs:
        log('mesh', o.name, len(o.data.vertices))
    select_only([arm] + mesh_objs, arm)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'footballer.glb'), export_format='GLB',
                              use_selection=True, export_animations=False, export_skins=True,
                              export_yup=True, export_apply=False, export_image_format='NONE',
                              export_materials='PLACEHOLDER', export_tangents=True)
    # 2) skeleton + animations (the body mesh is included so the importer builds a Skeleton3D)
    body_obj = bpy.data.objects['Body']
    select_only([arm, body_obj], arm)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'football_anims.glb'), export_format='GLB',
                              use_selection=True, export_animations=True, export_animation_mode='ACTIONS',
                              export_force_sampling=False, export_optimize_animation_size=True,
                              export_skins=True, export_yup=True, export_def_bones=False,
                              export_image_format='NONE', export_materials='NONE',
                              export_frame_range=False, export_bake_animation=False,
                              export_anim_single_armature=True, export_anim_slide_to_zero=True)
    log('export done %.1fs' % (time.time() - t0))
    if 'blend' in OPTS:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'debug.blend'))


if __name__ == '__main__':
    main()
