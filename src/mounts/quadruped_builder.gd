class_name QuadrupedBuilder
extends RefCounted
## Procedural clay horses and camels: a small skeleton (body, neck, head, tail and
## two-bone legs) and a rigidly skinned, rounded mesh with tack (saddle, blanket,
## bridle, tassels). Bones have identity rest rotations; legs point down (-Y), so
## HumanoidRig.solve_two_bone drives them directly. Model faces -Z, origin on the ground.

enum { ROOT, BODY, NECK, HEAD, TAIL, FL_U, FL_L, FR_U, FR_L, HL_U, HL_L, HR_U, HR_L }
const NAMES := ["root", "body", "neck", "head", "tail", "fl_u", "fl_l", "fr_u", "fr_l", "hl_u", "hl_l", "hr_u", "hr_l"]
const PARENT := [-1, 0, 1, 2, 1, 1, 5, 1, 7, 1, 9, 1, 11]
const LEGS := [[FL_U, FL_L, -1.0, true], [FR_U, FR_L, 1.0, true], [HL_U, HL_L, -1.0, false], [HR_U, HR_L, 1.0, false]]

const COATS := {
	"horse": [Color(0.45, 0.28, 0.17), Color(0.6, 0.4, 0.24), Color(0.85, 0.82, 0.76), Color(0.22, 0.16, 0.13), Color(0.7, 0.52, 0.34), Color(0.55, 0.5, 0.48)],
	"camel": [Color(0.78, 0.62, 0.42), Color(0.72, 0.55, 0.36), Color(0.84, 0.7, 0.5), Color(0.64, 0.48, 0.32)],
}
const BLANKETS := [Color(0.7, 0.16, 0.16), Color(0.15, 0.42, 0.5), Color(0.82, 0.6, 0.18), Color(0.35, 0.2, 0.45), Color(0.18, 0.45, 0.3)]

static func params(kind: String) -> Dictionary:
	if kind == "camel":
		return {"H": 1.72, "L": 1.9, "w": 0.24, "up_f": 0.86, "lo_f": 0.84, "up_h": 0.86, "lo_h": 0.84, "hz": 0.72,
			"neck": Vector3(0, 0.05, -0.85), "head": Vector3(0, 0.65, -0.75), "tail": Vector3(0, 0.05, 0.95),
			"saddle": Vector3(0, 2.62, 0.08), "speed": {"walk": 1.6, "trot": 4.0, "canter": 7.0, "gallop": 10.2}}
	return {"H": 1.2, "L": 1.75, "w": 0.23, "up_f": 0.55, "lo_f": 0.6, "up_h": 0.55, "lo_h": 0.6, "hz": 0.62,
		"neck": Vector3(0, 0.2, -0.8), "head": Vector3(0, 0.56, -0.56), "tail": Vector3(0, 0.18, 0.92),
		"saddle": Vector3(0, 1.74, 0.02), "speed": {"walk": 1.7, "trot": 3.6, "canter": 7.2, "gallop": 13.5}}

static func rest_positions(kind: String) -> Array:
	## Model-space joint positions in the rest pose.
	var p := params(kind)
	var H: float = p.H
	var w: float = p.w
	var hz: float = p.hz
	var pos := []
	pos.resize(NAMES.size())
	pos[ROOT] = Vector3.ZERO
	pos[BODY] = Vector3(0, H, 0)
	pos[NECK] = pos[BODY] + (p.neck as Vector3)
	pos[HEAD] = pos[NECK] + (p.head as Vector3)
	pos[TAIL] = pos[BODY] + (p.tail as Vector3)
	pos[FL_U] = Vector3(-w, H - 0.08, -hz)
	pos[FR_U] = Vector3(w, H - 0.08, -hz)
	pos[HL_U] = Vector3(-w, H - 0.02, hz)
	pos[HR_U] = Vector3(w, H - 0.02, hz)
	pos[FL_L] = pos[FL_U] + Vector3(0, -float(p.up_f), 0)
	pos[FR_L] = pos[FR_U] + Vector3(0, -float(p.up_f), 0)
	pos[HL_L] = pos[HL_U] + Vector3(0, -float(p.up_h), 0)
	pos[HR_L] = pos[HR_U] + Vector3(0, -float(p.up_h), 0)
	return pos

static func build_skeleton(kind: String) -> Skeleton3D:
	var sk := Skeleton3D.new()
	sk.name = "Skeleton3D"
	var pos := rest_positions(kind)
	for i in NAMES.size():
		sk.add_bone(NAMES[i])
	for i in NAMES.size():
		if PARENT[i] >= 0:
			sk.set_bone_parent(i, PARENT[i])
			sk.set_bone_rest(i, Transform3D(Basis.IDENTITY, (pos[i] as Vector3) - (pos[PARENT[i]] as Vector3)))
		else:
			sk.set_bone_rest(i, Transform3D.IDENTITY)
	sk.reset_bone_poses()
	return sk

static func build_skin(kind: String) -> Skin:
	var s := Skin.new()
	var pos := rest_positions(kind)
	for i in NAMES.size():
		s.add_named_bind(NAMES[i], Transform3D(Basis.IDENTITY, -(pos[i] as Vector3)))
	return s

static func mesh(kind: String, variant: int) -> ArrayMesh:
	var key := "quad:%s:%d" % [kind, variant]
	if Assets.has_mesh(key):
		return Assets.get_mesh(key)
	var m := _build(kind, variant)
	Assets.put_mesh(key, m)
	return m

static func _build(kind: String, variant: int) -> ArrayMesh:
	var rng := RandomNumberGenerator.new()
	rng.seed = 77 + variant * 131 + (999 if kind == "camel" else 0)
	var p := params(kind)
	var pos := rest_positions(kind)
	var coats: Array = COATS[kind]
	var coat: Color = coats[variant % coats.size()]
	var dark := coat.darkened(0.45)
	var mane := dark if kind == "horse" else coat.darkened(0.15)
	var cm := ClayMesh.new(true)
	cm.wobble = 0.012
	var H: float = p.H
	var L: float = p.L
	var B: Vector3 = pos[BODY]
	# --- body ---
	cm.bone = BODY
	if kind == "horse":
		cm.ellipsoid(B + Vector3(0, 0.02, 0), Vector3(0.38, 0.4, 0.8), coat, 18, 12)
		cm.ellipsoid(B + Vector3(0, 0.04, -0.52), Vector3(0.37, 0.43, 0.44), coat, 14, 10)    # chest
		cm.ellipsoid(B + Vector3(0, 0.08, 0.52), Vector3(0.4, 0.43, 0.47), coat, 14, 10)     # hindquarters
		cm.ellipsoid(B + Vector3(0, -0.22, 0.0), Vector3(0.32, 0.22, 0.56), coat.lightened(0.04), 12, 8)
	else:
		cm.ellipsoid(B + Vector3(0, 0.02, 0), Vector3(0.38, 0.36, 0.82), coat, 18, 12)
		cm.ellipsoid(B + Vector3(0, 0.02, -0.55), Vector3(0.34, 0.38, 0.4), coat, 14, 10)
		cm.ellipsoid(B + Vector3(0, 0.0, 0.55), Vector3(0.33, 0.34, 0.38), coat, 14, 10)
		# hump
		cm.ellipsoid(B + Vector3(0, 0.42, 0.06), Vector3(0.28, 0.34, 0.46), coat.lightened(0.03), 14, 10)
		cm.ellipsoid(B + Vector3(0, -0.3, -0.35), Vector3(0.16, 0.12, 0.18), coat.darkened(0.15), 8, 6)   # chest pad
	# --- neck & head ---
	cm.bone = NECK
	var N: Vector3 = pos[NECK]
	var Hd: Vector3 = pos[HEAD]
	if kind == "horse":
		cm.tube(PackedVector3Array([N + Vector3(0, -0.15, 0.2), N, N.lerp(Hd, 0.55), Hd + Vector3(0, -0.02, 0.04)]),
			PackedFloat32Array([0.3, 0.25, 0.19, 0.15]), coat, 12, false, false, 0.92)
		# mane along the top of the neck
		for k in 6:
			var t := float(k) / 5.0
			var q := N.lerp(Hd, t) + Vector3(0, 0.17 - t * 0.04, 0.06)
			cm.ellipsoid(q, Vector3(0.05, 0.1, 0.1), mane, 6, 4)
	else:
		var mid := N + Vector3(0, -0.32, -0.38)
		cm.tube(PackedVector3Array([N + Vector3(0, 0.05, 0.25), N, mid, mid + Vector3(0, 0.25, -0.25), Hd + Vector3(0, -0.05, 0.08)]),
			PackedFloat32Array([0.28, 0.22, 0.15, 0.13, 0.12]), coat, 10, false, false, 0.95)
	cm.bone = HEAD
	var hb := Basis(Vector3.RIGHT, -deg_to_rad(50.0 if kind == "horse" else 6.0))
	var hl := 0.33 if kind == "horse" else 0.3
	cm.ellipsoid(Hd + hb * Vector3(0, 0, -0.08), Vector3(0.13, 0.15, hl), coat, 12, 8, hb)
	cm.ellipsoid(Hd + hb * Vector3(0, -0.04, -hl * 0.9), Vector3(0.1, 0.1, 0.12), coat.darkened(0.12), 10, 6, hb)  # muzzle
	for s: float in [-1.0, 1.0]:
		cm.sphere(Hd + hb * Vector3(s * 0.11, 0.06, -0.02), 0.03, Color(0.08, 0.06, 0.05), 6, 4)                # eyes
		cm.ellipsoid(Hd + Vector3(s * 0.07, 0.17, 0.08), Vector3(0.03, 0.08, 0.04), coat.darkened(0.08), 6, 4, Basis(Vector3.FORWARD, s * 0.3))  # ears
	# bridle
	var leather := Color(0.32, 0.18, 0.1)
	cm.torus(Hd + hb * Vector3(0, -0.02, -hl * 0.6), 0.115, 0.012, leather, 12, 4, hb * Basis(Vector3.RIGHT, PI * 0.5))
	if kind == "camel":
		# tasselled head collar
		for k in 5:
			cm.sphere(Hd + hb * Vector3(-0.12 + k * 0.06, -0.14, -0.05), 0.025, BLANKETS[(variant + k) % BLANKETS.size()], 5, 3)
	# --- tail ---
	cm.bone = TAIL
	var T: Vector3 = pos[TAIL]
	if kind == "horse":
		cm.tube(PackedVector3Array([T, T + Vector3(0, -0.2, 0.18), T + Vector3(0, -0.62, 0.24), T + Vector3(0, -0.95, 0.2)]),
			PackedFloat32Array([0.07, 0.11, 0.1, 0.05]), mane, 8, true, true)
	else:
		cm.tube(PackedVector3Array([T, T + Vector3(0, -0.3, 0.1), T + Vector3(0, -0.6, 0.1)]), PackedFloat32Array([0.05, 0.04, 0.05]), coat.darkened(0.1), 6, true, true)
	# --- legs ---
	for leg: Array in LEGS:
		var ui: int = leg[0]
		var li: int = leg[1]
		var front: bool = leg[3]
		var J: Vector3 = pos[ui]
		var M: Vector3 = pos[li]
		var lo := float(p.lo_f if front else p.lo_h)
		var F := M + Vector3(0, -lo, 0)
		cm.bone = ui
		var thick := 0.15 if kind == "horse" else 0.115
		cm.tube(PackedVector3Array([J + Vector3(0, 0.14, 0), J.lerp(M, 0.45), M]), PackedFloat32Array([thick * 1.45, thick, thick * 0.66]), coat, 9, false, false)
		cm.bone = li
		cm.sphere(M, thick * 0.68, coat.darkened(0.04), 8, 6)
		cm.tube(PackedVector3Array([M, M.lerp(F, 0.6), F + Vector3(0, 0.09, 0)]), PackedFloat32Array([thick * 0.56, thick * 0.44, thick * 0.5]), coat, 8, false, false)
		if kind == "horse":
			cm.lathe(PackedVector2Array([Vector2(0.075, 0.0), Vector2(0.07, 0.1), Vector2(0.0, 0.1)]), Color(0.18, 0.14, 0.12), 10, Transform3D(Basis.IDENTITY, F))
			if variant % 3 == 0:
				cm.tube(PackedVector3Array([F + Vector3(0, 0.1, 0), F + Vector3(0, 0.26, 0)]), PackedFloat32Array([0.07, 0.065]), Color(0.92, 0.9, 0.85), 8, false, false)   # socks
		else:
			cm.ellipsoid(F + Vector3(0, 0.04, -0.03), Vector3(0.1, 0.05, 0.13), coat.darkened(0.2), 10, 5)   # padded foot
	# --- tack ---
	cm.bone = BODY
	var S: Vector3 = p.saddle
	var blanket: Color = BLANKETS[(variant * 3 + 1) % BLANKETS.size()]
	var trim: Color = BLANKETS[(variant * 3 + 3) % BLANKETS.size()].lightened(0.2)
	if kind == "horse":
		var sb := S + Vector3(0, -0.14, 0.02)
		cm.rounded_box(sb + Vector3(0, -0.06, 0), Vector3(0.78, 0.08, 0.72), 0.04, blanket, 1)
		cm.rounded_box(sb + Vector3(0, -0.1, 0), Vector3(0.82, 0.03, 0.76), 0.02, trim, 1)
		for s: float in [-1.0, 1.0]:
			cm.rounded_box(sb + Vector3(s * 0.38, -0.32, 0), Vector3(0.05, 0.44, 0.64), 0.03, blanket, 1)
			cm.rounded_box(sb + Vector3(s * 0.4, -0.55, 0), Vector3(0.04, 0.03, 0.66), 0.01, trim, 1)
			cm.capsule(sb + Vector3(s * 0.3, -0.05, -0.05), sb + Vector3(s * 0.32, -0.62, -0.05), 0.012, 0.012, leather, 4, 1)   # stirrup leather
			cm.torus(sb + Vector3(s * 0.32, -0.66, -0.05), 0.05, 0.01, Color(0.6, 0.55, 0.45), 8, 3)
		cm.ellipsoid(sb + Vector3(0, 0.02, 0.02), Vector3(0.24, 0.08, 0.3), leather, 12, 6)       # seat
		cm.ellipsoid(sb + Vector3(0, 0.08, -0.24), Vector3(0.1, 0.09, 0.06), leather.darkened(0.1), 8, 5)   # pommel
		cm.ellipsoid(sb + Vector3(0, 0.1, 0.26), Vector3(0.2, 0.1, 0.06), leather.darkened(0.1), 8, 5)      # cantle
	else:
		var sb := S + Vector3(0, -0.2, 0)
		cm.ellipsoid(sb + Vector3(0, -0.1, 0), Vector3(0.48, 0.12, 0.55), blanket, 14, 6)
		for s: float in [-1.0, 1.0]:
			cm.rounded_box(sb + Vector3(s * 0.45, -0.42, 0), Vector3(0.05, 0.6, 0.7), 0.03, blanket, 1)
			for k in 4:
				cm.sphere(sb + Vector3(s * 0.48, -0.75, -0.27 + k * 0.18), 0.04, trim, 5, 3)
		cm.capsule(sb + Vector3(0, 0.0, -0.3), sb + Vector3(0, 0.28, -0.32), 0.03, 0.03, Color(0.45, 0.3, 0.18), 6, 1)   # saddle post
		cm.capsule(sb + Vector3(0, 0.0, 0.3), sb + Vector3(0, 0.22, 0.32), 0.03, 0.03, Color(0.45, 0.3, 0.18), 6, 1)
		cm.ellipsoid(sb + Vector3(0, 0.05, 0), Vector3(0.22, 0.07, 0.26), Color(0.5, 0.2, 0.18), 10, 5)
	var m := cm.commit()
	m.surface_set_material(0, Assets.mat_skinned)
	return m
