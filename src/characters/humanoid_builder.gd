class_name HumanoidBuilder
extends RefCounted
## Builds a skinned soft-clay character mesh for a HumanoidRig and a "look"
## dictionary (see CharacterLooks). One surface, one material -> one draw call.
##
## Layering: body (torso lathe, limbs, head) -> garment shell (robe/tunic/...)
## -> vest / sash / straps. Each layer is derived from the radius profile of
## the layer below, so nothing pokes through for any body archetype.

const R = preload("res://src/characters/humanoid_rig.gd")

var rig: HumanoidRig
var look: Dictionary
var cm: ClayMesh
var L: Dictionary
var q := 1.0
var s := 1.0
var P: Array
var _wf_cache := {}
## Torso radius profiles (x radius, y) bottom -> top.
var body_prof := PackedVector2Array()
var shell_prof := PackedVector2Array()
var zr_body := 0.76
var zr_cloth := 0.8
var r_neck := 0.05
## Outer x extent of the thighs (trousers) at the hip: the pelvis must cover it.
var hip_r_min := 0.0

static func build(p_rig: HumanoidRig, p_look: Dictionary, lod := 0) -> ArrayMesh:
	var b := HumanoidBuilder.new()
	b.rig = p_rig
	b.look = p_look
	b.q = [1.0, 0.6, 0.38][clampi(lod, 0, 2)]
	b.cm = ClayMesh.new(true)
	b.cm.down_ao = 0.25
	b.L = p_rig.lengths
	b.s = p_rig.lengths.scale
	b.P = p_rig.pos
	b._build()
	var m := b.cm.commit()
	if m.get_surface_count() > 0:
		m.surface_set_material(0, Assets.mat_skinned)
	return m

func sg(n: int) -> int:
	return maxi(4, int(round(n * q)))

static func seg_dist(pt: Vector3, a: Vector3, b: Vector3) -> float:
	var ab := b - a
	var l2 := ab.length_squared()
	if l2 < 1e-10:
		return pt.distance_to(a)
	var t := clampf((pt - a).dot(ab) / l2, 0.0, 1.0)
	return pt.distance_to(a + ab * t)

func wf(bone_list: Array, sharp := 5.0) -> Callable:
	## Inverse-distance-to-bone-segment skin weights (top 4 bones).
	var key := str(bone_list) + str(sharp)
	if _wf_cache.has(key):
		return _wf_cache[key]
	var segs := []
	for bi in bone_list:
		segs.append([bi, rig.pos[bi], rig.bone_end(bi)])
	var fn := func(pt: Vector3) -> Array:
		var n := segs.size()
		var bs := PackedInt32Array([0, 0, 0, 0])
		var ws := PackedFloat32Array([0.0, 0.0, 0.0, 0.0])
		var raw := []
		for sgm in segs:
			var d := HumanoidBuilder.seg_dist(pt, sgm[1], sgm[2])
			raw.append([sgm[0], 1.0 / pow(d + 0.012, sharp)])
		if n > 4:
			raw.sort_custom(func(x, y): return x[1] > y[1])
			n = 4
		var tot := 0.0
		for i in n:
			tot += raw[i][1]
		for i in n:
			bs[i] = raw[i][0]
			ws[i] = raw[i][1] / tot
		return [bs, ws]
	_wf_cache[key] = fn
	return fn

func rigid(bone_i: int) -> void:
	cm.weight_fn = Callable()
	cm.bone = bone_i

func skirt_wf() -> Callable:
	## Long garments: torso weights above the hips, blending toward the thighs below.
	var hy: float = rig.pos[R.HIPS].y
	var ky: float = rig.pos[R.SHIN_L].y
	var torso_fn := wf([R.HIPS, R.SPINE, R.CHEST, R.NECK], 4.0)
	var fn := func(pt: Vector3) -> Array:
		if pt.y > hy - 0.03:
			return torso_fn.call(pt)
		var t := clampf((hy - 0.03 - pt.y) / maxf(hy - ky, 0.05), 0.0, 1.5)
		var wl := clampf(t * 0.55, 0.0, 0.72)
		var side := smoothstep(-0.07, 0.07, pt.x)
		return [PackedInt32Array([R.HIPS, R.THIGH_L, R.THIGH_R, 0]), PackedFloat32Array([1.0 - wl, wl * (1.0 - side), wl * side, 0.0])]
	return fn

static func prof_r(prof: PackedVector2Array, y: float) -> float:
	if prof.is_empty():
		return 0.0
	if y <= prof[0].y:
		return prof[0].x
	for i in range(1, prof.size()):
		if y <= prof[i].y:
			var t := (y - prof[i - 1].y) / maxf(prof[i].y - prof[i - 1].y, 1e-5)
			return lerpf(prof[i - 1].x, prof[i].x, t)
	return prof[prof.size() - 1].x

func on_shell(x_frac: float, y: float, extra := 0.0) -> Vector3:
	## Point on the front of the garment shell at height y, x = x_frac * radius.
	var r := prof_r(shell_prof, y) + extra
	var x := x_frac * r
	var z := -zr_cloth * r * sqrt(maxf(1.0 - x_frac * x_frac, 0.0))
	return Vector3(x, y, z)

# -----------------------------------------------------------------------------
func _build() -> void:
	var girth: float = look.get("girth", rig.p.get("girth", 0.3))
	var muscle: float = rig.p.get("muscle", 0.3)
	var top: String = look.get("top", "robe")
	cm.wobble = 0.0035 * s
	cm.wobble_freq = 7.0
	zr_body = 0.68 + 0.16 * girth + 0.06 * muscle
	zr_cloth = zr_body + 0.05
	r_neck = (0.05 + 0.022 * muscle + 0.01 * girth) * s
	_build_legs(girth, muscle)
	_build_torso(girth, muscle, top)
	_build_garment(girth, top)
	_build_accessories(top)
	_build_arms(girth, muscle, top)
	cm.weight_fn = wf([R.CHEST, R.NECK, R.HEAD], 5.0)
	cm.capsule(P[R.NECK] + Vector3(0, -0.03 * s, 0), P[R.HEAD] + Vector3(0, 0.035 * s, 0), r_neck, r_neck * 0.9, look.get("skin", Color(0.8, 0.6, 0.45)), sg(10), 2)
	_build_head()

# ---------------- legs ---------------------------------------------------------------
func _build_legs(girth: float, muscle: float) -> void:
	var pants: String = look.get("pants", "sirwal")
	var pants_col: Color = look.get("pants_col", Color(0.85, 0.8, 0.7))
	var shoe_col: Color = look.get("shoe_col", Color(0.4, 0.25, 0.15))
	var rt := (0.074 + 0.035 * girth + 0.02 * muscle) * s
	var rk := 0.054 * s * (1.0 + 0.3 * girth)
	var ra := 0.038 * s
	for side in [-1, 1]:
		var th := R.THIGH_L if side < 0 else R.THIGH_R
		var kn: Vector3 = P[th + 1]
		var an: Vector3 = P[th + 2]
		cm.weight_fn = wf([R.HIPS, th, th + 1], 6.0)
		hip_r_min = absf(P[th].x) + rt * (1.3 if pants == "sirwal" else 1.05) + 0.008 * s
		if pants == "sirwal":
			cm.capsule(P[th] + Vector3(0, 0.02, 0), kn, rt * 1.3, rk * 1.4, pants_col, sg(10), sg(4))
			cm.weight_fn = wf([th, th + 1, th + 2], 6.0)
			cm.capsule(kn + Vector3(0, -0.02, 0), an + Vector3(0, 0.055 * s, 0), rk * 1.5, ra * 1.45, pants_col, sg(10), sg(4))
			cm.weight_fn = wf([th + 1, th + 2], 6.0)
			cm.torus(an + Vector3(0, 0.05 * s, 0), ra * 1.2, ra * 0.42, pants_col.darkened(0.12), sg(10), 5)
		else:
			cm.capsule(P[th] + Vector3(0, 0.02, 0), kn, rt * 1.05, rk * 1.05, pants_col, sg(10), sg(4))
			cm.weight_fn = wf([th, th + 1, th + 2], 6.0)
			cm.capsule(kn, an + Vector3(0, 0.03 * s, 0), rk * 1.02, ra * 1.1, pants_col, sg(9), sg(4))
		# slipper with a slightly upturned toe
		cm.weight_fn = wf([th + 1, th + 2, th + 3], 6.0)
		var fs := s * (1.0 + 0.15 * girth)
		var fc := Vector3(an.x, 0.045 * s, an.z - 0.045 * s)
		cm.ellipsoid(fc, Vector3(0.054, 0.047, 0.12) * fs, shoe_col, sg(12), sg(7))
		cm.capsule(fc + Vector3(0, -0.012, -0.07) * fs, fc + Vector3(0, 0.0, -0.13) * fs, 0.034 * fs, 0.014 * fs, shoe_col, sg(8), 2)

# ---------------- torso body ---------------------------------------------------------------
func _build_torso(girth: float, muscle: float, top: String) -> void:
	var hy: float = P[R.HIPS].y
	var sw: float = L.shoulder_w
	var hw: float = L.hip_w
	var rt := (0.074 + 0.035 * girth + 0.02 * muscle) * s
	var r_pelvis := maxf(hw + rt * 0.72, hip_r_min)
	var r_waist := (0.12 + 0.09 * girth + 0.01 * muscle) * s
	var r_chest := (0.14 + 0.045 * muscle + 0.05 * girth) * s
	var r_sh := sw + 0.012 * s
	var sh_y: float = P[R.UARM_L].y
	var neck_y: float = P[R.NECK].y
	var chest_y: float = P[R.CHEST].y
	var spine_y: float = P[R.SPINE].y
	body_prof = PackedVector2Array([
		Vector2(0.0, hy - 0.15 * s), Vector2(r_pelvis * 0.6, hy - 0.135 * s), Vector2(r_pelvis * 0.9, hy - 0.09 * s),
		Vector2(r_pelvis, hy - 0.03 * s), Vector2(r_waist, spine_y + 0.04 * s), Vector2(r_chest, chest_y),
		Vector2(lerpf(r_chest, r_sh, 0.75), lerpf(chest_y, sh_y, 0.62)), Vector2(r_sh, sh_y + 0.02 * s),
		Vector2(r_sh * 0.84, sh_y + 0.058 * s), Vector2(0.5 * sw, neck_y - 0.008 * s),
		Vector2(r_neck * 1.05, neck_y + 0.004 * s), Vector2(0.0, neck_y + 0.01 * s)])
	# garment shell over the torso (loose garments hang straight past the waist)
	var loose := top in ["robe", "dress", "coat"]
	var t := 0.016 * s
	shell_prof = PackedVector2Array()
	for i in range(3, body_prof.size() - 2):
		var v := body_prof[i]
		var r := v.x + t
		if loose and i == 4:
			r = maxf(r, lerpf(body_prof[3].x, body_prof[5].x, 0.45) + t)
		shell_prof.append(Vector2(r, v.y + (0.004 * s if i >= 7 else 0.0)))
	var skin: Color = look.get("skin", Color(0.8, 0.6, 0.45))
	var under: Color = look.get("top_col", Color(0.9, 0.88, 0.82)) if top != "none" else skin
	cm.weight_fn = wf([R.HIPS, R.SPINE, R.CHEST, R.NECK], 4.0)
	cm.lathe(body_prof, under, sg(18), Transform3D(Basis.from_scale(Vector3(1.0, 1.0, zr_body)), Vector3.ZERO))

# ---------------- garment ----------------------------------------------------------------------
const LEATHER := Color(0.42, 0.27, 0.16)

func _build_garment(girth: float, top: String) -> void:
	if top == "none":
		return
	var hy: float = P[R.HIPS].y
	var top_col: Color = look.get("top_col", Color(0.92, 0.9, 0.85))
	var trim_col: Color = look.get("trim_col", top_col.darkened(0.25))
	var knee_y: float = P[R.SHIN_L].y
	var neck_y: float = P[R.NECK].y
	var long_g := top in ["robe", "dress", "coat"]
	var hem_y := 0.07 * s
	match top:
		"dress": hem_y = 0.04 * s
		"coat": hem_y = 0.11 * s
		"tunic", "armor": hem_y = knee_y - 0.03 * s
	var r_hip := prof_r(shell_prof, hy - 0.03 * s) + 0.006 * s
	var flare := 1.0 + 0.22 * girth
	var r_hem: float = (r_hip * 1.12 + 0.035 * s) * flare
	if top == "dress":
		r_hem *= 1.15
	if not long_g:
		r_hem = r_hip * 1.12 + 0.02 * s
	var band := 0.055 * s if long_g else 0.04 * s
	var main_c := top_col
	var hem_c := trim_col
	if top == "armor":
		main_c = Color(0.56, 0.57, 0.6)
		hem_c = LEATHER
	var pts := PackedVector2Array()
	var cols := PackedColorArray()
	var add := func(r: float, y: float, c: Color) -> void:
		pts.append(Vector2(r, y))
		cols.append(c)
	add.call(r_hem - 0.016 * s, hem_y + 0.008 * s, hem_c)
	add.call(r_hem, hem_y, hem_c)
	add.call(r_hem * 0.992, hem_y + band, hem_c)
	add.call(r_hem * 0.992, hem_y + band, main_c)
	if top == "armor":
		# lamellar rows: thin dark lines between metal bands
		var row_y := hem_y + band
		var r0 := r_hem * 0.992
		for k in 3:
			var y1 := lerpf(row_y, hy - 0.04 * s, float(k + 1) / 3.0)
			var r1 := lerpf(r0, r_hip, float(k + 1) / 3.0)
			add.call(r1, y1 - 0.006 * s, main_c)
			add.call(r1, y1 - 0.006 * s, main_c.darkened(0.35))
			add.call(r1, y1, main_c.darkened(0.35))
			add.call(r1, y1, main_c)
	else:
		var ym := lerpf(hem_y + band, hy - 0.05 * s, 0.5)
		add.call(lerpf(r_hem * 0.99, r_hip, 0.58), ym, main_c)
	add.call(r_hip, hy - 0.05 * s, main_c)
	for v in shell_prof:
		if v.y > hy - 0.04 * s:
			add.call(v.x, v.y, main_c)
	# collar: rolled edge around the neck
	add.call(r_neck + 0.02 * s, neck_y + 0.006 * s, hem_c)
	add.call(r_neck + 0.006 * s, neck_y - 0.012 * s, hem_c)
	cm.weight_fn = skirt_wf()
	cm.gloss = 0.4 if top == "armor" else 0.0
	cm.fold_n = 6 + int(look.get("seed", 0)) % 4
	cm.fold_amp = (0.04 if long_g else 0.025) * (0.0 if top == "armor" else 1.0)
	cm.fold_y0 = hem_y
	cm.fold_y1 = hy - 0.08 * s
	cm.fold_seed = float(int(look.get("seed", 0)) % 97) * 0.37
	var base := Transform3D(Basis.from_scale(Vector3(1.0, 1.0, zr_cloth)), Vector3.ZERO)
	if top == "coat":
		# open-front coat: a trim-coloured placket down the front
		var fb := deg_to_rad(26.0)
		var front := -PI * 0.5
		var pc := PackedColorArray()
		for c in cols:
			pc.append(trim_col)
		cm.lathe(pts, top_col, sg(24), base, cols, TAU - fb, false, false, front - fb * 0.5)
		cm.lathe(pts, trim_col, maxi(2, sg(3)), base, pc, fb, false, false, front + fb * 0.5)
	else:
		cm.lathe(pts, top_col, sg(24), base, cols)
	cm.fold_amp = 0.0
	cm.fold_n = 0
	cm.gloss = 0.0
	if top == "armor":
		var mus: float = rig.p.get("muscle", 0.3)
		for side in [-1, 1]:
			var ua := R.UARM_L if side < 0 else R.UARM_R
			cm.weight_fn = wf([ua - 1, ua, R.CHEST], 5.0)
			cm.gloss = 0.45
			cm.ellipsoid(P[ua] + Vector3(side * 0.025 * s, 0.03 * s, 0), Vector3(0.105, 0.08, 0.105) * s * (0.8 + mus * 0.4), Color(0.52, 0.53, 0.56), sg(12), sg(7), Basis.IDENTITY, 0.35)
			cm.gloss = 0.0

# ---------------- vest, sash, bag ----------------------------------------------------------------
func _build_accessories(top: String) -> void:
	var hy: float = P[R.HIPS].y
	var spine_y: float = P[R.SPINE].y
	var chest_y: float = P[R.CHEST].y
	var sh_y: float = P[R.UARM_L].y
	var neck_y: float = P[R.NECK].y
	var vest_t := 0.0
	if look.get("vest", false) and top != "armor":
		var vc: Color = look.get("vest_col", Color(0.55, 0.2, 0.22))
		var edge: Color = look.get("vest_trim", vc.darkened(0.3))
		vest_t = 0.014 * s
		var ys := [spine_y - 0.05 * s, spine_y + 0.03 * s, chest_y, lerpf(chest_y, sh_y, 0.6), sh_y + 0.024 * s, sh_y + 0.06 * s, neck_y - 0.004 * s]
		var vp := PackedVector2Array()
		var y0: float = ys[0]
		vp.append(Vector2(prof_r(shell_prof, y0) + vest_t - 0.012 * s, y0 + 0.006 * s))
		for y in ys:
			vp.append(Vector2(prof_r(shell_prof, y) + vest_t, y))
		var gap := deg_to_rad(56.0)
		var phi0 := -PI * 0.5 - gap * 0.5
		cm.weight_fn = wf([R.SPINE, R.CHEST, R.NECK], 4.0)
		cm.lathe(vp, vc, sg(22), Transform3D(Basis.from_scale(Vector3(1.0, 1.0, zr_cloth)), Vector3.ZERO), PackedColorArray(), TAU - gap, false, false, phi0)
		# piping along the open front edges
		for ph in [phi0, phi0 - (TAU - gap)]:
			var ep := PackedVector3Array()
			var er := PackedFloat32Array()
			for k in range(1, vp.size()):
				var v := vp[k]
				ep.append(Vector3(v.x * cos(ph), v.y, v.x * sin(ph) * zr_cloth))
				er.append(0.009 * s)
			cm.tube(ep, er, edge, 5)
	var sash: Color = look.get("sash_col", Color(0, 0, 0, 0))
	if sash.a > 0.0:
		var by := spine_y - 0.01 * s
		var rt := 0.03 * s
		var rr := prof_r(shell_prof, by) + vest_t * 0.5 + rt * 0.5
		cm.weight_fn = wf([R.HIPS, R.SPINE], 4.0)
		cm.torus(Vector3(0, by, 0), rr, rt, sash, sg(22), 6, Basis.from_scale(Vector3(1.0, 1.0, zr_cloth)), 1.7)
		# knot
		cm.ellipsoid(on_shell(0.45, by, rt * 1.2), Vector3(0.035, 0.03, 0.022) * s, sash.darkened(0.08), 8, 6)
	if look.get("bag", false):
		cm.weight_fn = wf([R.HIPS, R.SPINE, R.CHEST], 4.0)
		var strap := PackedVector3Array()
		var srad := PackedFloat32Array()
		strap.append(Vector3(-0.5 * L.shoulder_w, sh_y + 0.075 * s, 0.03 * s))
		for k in 6:
			var t := float(k) / 5.0
			var y := lerpf(sh_y + 0.04 * s, hy - 0.04 * s, t)
			strap.append(on_shell(lerpf(-0.55, 0.88, t), y, vest_t + 0.008 * s))
		for k in strap.size():
			srad.append(0.012 * s)
		cm.tube(strap, srad, Color(0.36, 0.22, 0.12), 5, false, true, 0.55)
		var bx := prof_r(shell_prof, hy - 0.06 * s) + 0.03 * s
		var bag_col := Color(0.47, 0.3, 0.17)
		cm.rounded_box(Vector3(bx, hy - 0.1 * s, -0.01 * s), Vector3(0.075, 0.17, 0.2) * s, 0.03 * s, bag_col, 1)
		cm.rounded_box(Vector3(bx + 0.012 * s, hy - 0.045 * s, -0.01 * s), Vector3(0.07, 0.07, 0.205) * s, 0.025 * s, bag_col.darkened(0.15), 1)
		cm.gloss = 0.8
		cm.sphere(Vector3(bx + 0.045 * s, hy - 0.07 * s, -0.01 * s), 0.012 * s, Color(0.8, 0.65, 0.3), 6, 4)
		cm.gloss = 0.0

# ---------------- arms ---------------------------------------------------------------------------
func _build_arms(girth: float, muscle: float, top: String) -> void:
	var skin: Color = look.get("skin", Color(0.8, 0.6, 0.45))
	var top_col: Color = look.get("top_col", Color(0.92, 0.9, 0.85))
	var trim_col: Color = look.get("trim_col", top_col.darkened(0.25))
	var sleeves: String = look.get("sleeves", "long")
	var sleeve_col: Color = look.get("sleeve_col", top_col)
	if top == "armor":
		sleeve_col = look.get("sleeve_col", Color(0.85, 0.82, 0.75))
	if top == "none":
		sleeves = "none"
	var wide := top in ["robe", "dress", "coat"]
	var r_up := (0.054 + 0.035 * muscle + 0.02 * girth) * s
	var r_fore := (0.044 + 0.022 * muscle + 0.012 * girth) * s
	var r_wrist := 0.033 * s
	for side in [-1, 1]:
		var cl := R.CLAV_L if side < 0 else R.CLAV_R
		var ua := cl + 1
		var fa := cl + 2
		var hd := cl + 3
		var sh: Vector3 = P[ua] + Vector3(0, -0.012 * s, 0)
		var el: Vector3 = P[fa]
		var wr: Vector3 = P[hd]
		if sleeves == "long":
			cm.weight_fn = wf([R.CHEST, cl, ua, fa], 6.0)
			cm.capsule(sh, el, r_up * 1.1, r_fore * 1.15, sleeve_col, sg(10), sg(4))
			cm.weight_fn = wf([ua, fa, hd], 6.0)
			var r_cuff := r_wrist * (1.75 if wide else 1.25)
			cm.capsule(el, wr + Vector3(0, 0.012 * s, 0), r_fore * 1.12, r_cuff, sleeve_col, sg(10), sg(3))
			cm.weight_fn = wf([fa, hd], 6.0)
			var axis := (wr - el).normalized()
			cm.torus(wr, r_cuff * 0.96, 0.011 * s, trim_col, sg(12), 5, ClayMesh.basis_y_to(axis))
			# wrist skin peeking out of the sleeve
			cm.capsule(wr - axis * 0.05 * s, wr + axis * 0.02 * s, r_wrist * 1.05, r_wrist, skin, sg(8), 2)
		else:
			cm.weight_fn = wf([R.CHEST, cl, ua, fa], 6.0)
			cm.capsule(sh, el, r_up, r_fore, skin, sg(10), sg(4))
			if sleeves == "short":
				cm.weight_fn = wf([R.CHEST, cl, ua], 6.0)
				var mid := sh.lerp(el, 0.55)
				cm.capsule(sh, mid, r_up * 1.16, r_up * 1.12, sleeve_col, sg(10), sg(3))
				var ax := (el - sh).normalized()
				cm.torus(mid + ax * 0.01 * s, r_up * 1.08, 0.01 * s, trim_col, sg(12), 5, ClayMesh.basis_y_to(ax))
			cm.weight_fn = wf([ua, fa, hd], 6.0)
			cm.capsule(el, wr + Vector3(0, 0.01, 0), r_fore, r_wrist, skin, sg(9), sg(3))
		# mitten hand + thumb
		cm.weight_fn = wf([fa, hd], 8.0)
		var hs := s * (1.0 + 0.15 * muscle)
		var hc := wr + Vector3(0.0, -L.hand * 0.45, -0.006 * s)
		cm.ellipsoid(hc, Vector3(0.034 * hs, L.hand * 0.55, 0.05 * hs), skin, sg(10), sg(7))
		cm.capsule(hc + Vector3(-side * 0.012 * hs, 0.018 * hs, -0.028 * hs), hc + Vector3(-side * 0.014 * hs, -0.014 * hs, -0.062 * hs), 0.017 * hs, 0.014 * hs, skin, sg(6), 2)

# ---------------- head -------------------------------------------------------------------------------
func _build_head() -> void:
	rigid(R.HEAD)
	var skin: Color = look.get("skin", Color(0.8, 0.6, 0.45))
	var hh: float = L.head_h
	var hc: Vector3 = P[R.HEAD] + Vector3(0, hh * 0.5, 0)
	var rx := hh * 0.42
	var ry := hh * 0.5
	var rz := hh * 0.46
	var jaw := float(look.get("jaw", 1.0))
	cm.wobble = 0.0025 * s
	cm.ellipsoid(hc, Vector3(rx, ry, rz), skin, sg(18), sg(13))
	# jaw/cheek volume
	cm.ellipsoid(hc + Vector3(0, -hh * 0.17, -rz * 0.16), Vector3(rx * 0.88 * jaw, ry * 0.56, rz * 0.84), skin, sg(14), sg(9))
	cm.wobble = 0.0
	var eye_y := hc.y + hh * 0.035
	var er: float = hh * 0.1 * look.get("eye_size", 1.0)
	var eye_x := rx * 0.38
	var hair_col: Color = look.get("hair_col", Color(0.12, 0.08, 0.06))
	var brow_col: Color = look.get("brow_col", hair_col)
	var lid_col := skin.darkened(0.06)
	for side in [-1, 1]:
		var ex: float = side * eye_x
		var zs := _surf_z(ex, eye_y - hc.y, rx, ry, rz) + hc.z
		cm.gloss = 0.5
		cm.ellipsoid(Vector3(ex, eye_y, zs + er * 0.32), Vector3(er * 0.84, er, er * 0.58), Color(0.97, 0.96, 0.93), sg(10), sg(7))
		cm.gloss = 1.0
		var iris: Color = look.get("eye_col", Color(0.2, 0.12, 0.07))
		var gx: float = -side * er * 0.04
		cm.ellipsoid(Vector3(ex + gx, eye_y - er * 0.06, zs - er * 0.12), Vector3(er * 0.6, er * 0.64, er * 0.3), iris, sg(9), sg(6))
		cm.ellipsoid(Vector3(ex + gx, eye_y - er * 0.06, zs - er * 0.28), Vector3(er * 0.33, er * 0.36, er * 0.16), Color(0.03, 0.02, 0.02), sg(7), sg(5))
		cm.sphere(Vector3(ex + gx + er * 0.2, eye_y + er * 0.18, zs - er * 0.4), er * 0.14, Color(1, 1, 1), 6, 4)
		cm.gloss = 0.0
		# upper lid
		var lid_drop := float(look.get("lid", 0.0))
		cm.ellipsoid(Vector3(ex, eye_y + er * (0.66 - lid_drop * 0.3), zs + er * 0.2), Vector3(er * 0.98, er * 0.48, er * 0.64), lid_col, sg(9), sg(5))
		# brow
		var bt := float(look.get("brow_thick", 1.0))
		var by := eye_y + er * 1.42
		var zb := _surf_z(ex, by - hc.y, rx, ry, rz) + hc.z
		var tilt := float(look.get("brow_tilt", 0.0))
		cm.capsule(Vector3(side * eye_x * 0.42, by - er * 0.05 - tilt * er * 0.6, zb - 0.004 * s), Vector3(side * eye_x * 1.5, by - er * 0.15 + tilt * er * 0.3, zb + er * 0.3), er * 0.25 * bt, er * 0.18 * bt, brow_col, 6, 2)
		# ear
		cm.ellipsoid(hc + Vector3(side * rx * 0.97, -hh * 0.02, rz * 0.08), Vector3(0.024, 0.05, 0.036) * (hh / 0.3), skin.darkened(0.04), 8, 6)
	# nose: bulbous clay nose
	var nz := hc.z - rz * 0.97
	var nose_s := float(look.get("nose", 1.0))
	cm.ellipsoid(Vector3(0, hc.y - hh * 0.065, nz + 0.002), Vector3(hh * 0.078, hh * 0.09, hh * 0.088) * nose_s, skin.darkened(0.04), sg(10), sg(7))
	# mouth
	var my := hc.y - hh * 0.215
	var mw := rx * 0.32 * float(look.get("mouth_w", 1.0))
	var smile := float(look.get("smile", 1.0))
	var mpts := PackedVector3Array()
	var mrad := PackedFloat32Array()
	for k in 5:
		var t := float(k) / 4.0 * 2.0 - 1.0
		var x := t * mw
		var y := my + (t * t - 0.3) * hh * 0.045 * smile
		var mz := _surf_z(x, y - hc.y + hh * 0.17, rx * 0.88 * jaw, ry * 0.56, rz * 0.84) + hc.z - rz * 0.16 - 0.002
		mpts.append(Vector3(x, y, mz))
		mrad.append(hh * 0.017)
	cm.tube(mpts, mrad, Color(0.38, 0.13, 0.11), 5)
	# cheeks
	var blush := 0.35 if look.get("blush", false) else 0.16
	for side in [-1, 1]:
		var cx: float = side * rx * 0.56
		cm.ellipsoid(Vector3(cx, hc.y - hh * 0.1, _surf_z(cx, -hh * 0.1, rx, ry, rz) + hc.z + 0.012 * s), Vector3(hh * 0.072, hh * 0.044, hh * 0.022), skin.lerp(Color(0.92, 0.45, 0.42), blush), 8, 5)
	_build_beard(hc, hh, rx, ry, rz, hair_col)
	_build_hair_and_headwear(hc, hh, rx, ry, rz, hair_col)

static func _surf_z(x: float, y: float, rx: float, ry: float, rz: float) -> float:
	var k := 1.0 - (x * x) / (rx * rx) - (y * y) / (ry * ry)
	return -rz * sqrt(maxf(k, 0.02))

func _build_beard(hc: Vector3, hh: float, rx: float, ry: float, rz: float, hair_col: Color) -> void:
	var beard: String = look.get("beard", "none")
	var bc: Color = look.get("beard_col", hair_col)
	cm.wobble = 0.0025 * s
	cm.wobble_freq = 14.0
	match beard:
		"short":
			cm.ellipsoid(hc + Vector3(0, -hh * 0.29, -rz * 0.36), Vector3(rx * 0.93, hh * 0.24, rz * 0.68), bc, sg(14), sg(9))
		"full":
			cm.ellipsoid(hc + Vector3(0, -hh * 0.35, -rz * 0.33), Vector3(rx * 0.99, hh * 0.33, rz * 0.76), bc, sg(14), sg(9))
		"long":
			cm.ellipsoid(hc + Vector3(0, -hh * 0.31, -rz * 0.38), Vector3(rx * 0.96, hh * 0.28, rz * 0.7), bc, sg(14), sg(9))
			cm.capsule(hc + Vector3(0, -hh * 0.45, -rz * 0.55), hc + Vector3(0, -hh * 0.95, -rz * 0.64), rx * 0.62, rx * 0.12, bc, sg(10), 3)
		"goatee":
			cm.ellipsoid(hc + Vector3(0, -hh * 0.36, -rz * 0.7), Vector3(rx * 0.3, hh * 0.14, rz * 0.3), bc, 10, 7)
	if beard != "none" or look.get("mustache", false):
		var my := hc.y - hh * 0.16
		for side in [-1, 1]:
			cm.capsule(Vector3(side * rx * 0.04, my, hc.z - rz * 0.95), Vector3(side * rx * 0.42, my - hh * 0.055, hc.z - rz * 0.78), hh * 0.042, hh * 0.022, bc, 7, 2)
	cm.wobble = 0.0

func _cowl(hc: Vector3, hh: float, rx: float, ry: float, rz: float, col: Color, front := 0.8, puff := 1.0) -> void:
	## Hood/hijab head covering: a surface of revolution around the face axis,
	## leaving an oval opening for the face.
	var prof := PackedVector2Array([
		Vector2(0.86, 0.07), Vector2(0.95, -0.005), Vector2(1.06 + 0.04 * puff, 0.14),
		Vector2(1.14 + 0.06 * puff, 0.48), Vector2(1.12 + 0.05 * puff, 0.9), Vector2(0.94, 1.36),
		Vector2(0.55, 1.7), Vector2(0.0, front + 1.04)])
	var b := Basis.from_scale(Vector3(rx * 0.98, ry * 0.96, rz)) * Basis(Vector3.RIGHT, PI * 0.5)
	cm.lathe(prof, col, sg(18), Transform3D(b, hc + Vector3(0, hh * 0.03, -rz * front)))

func _drape(hc: Vector3, hh: float, rx: float, col: Color, bottom_y: float, bottom_r: float) -> void:
	## Cloth falling from under the chin over the shoulders (closed ring).
	var sh_y: float = P[R.UARM_L].y
	var neck_y: float = P[R.NECK].y
	var prof := PackedVector2Array([
		Vector2(bottom_r - 0.016 * s, bottom_y + 0.01 * s), Vector2(bottom_r + 0.004 * s, bottom_y)])
	# follow the garment shell (plus clearance) up to the shoulders
	for k in range(1, 4):
		var y := lerpf(bottom_y, sh_y + 0.035 * s, float(k) / 3.0)
		prof.append(Vector2(maxf(prof_r(shell_prof, y) + 0.03 * s, bottom_r * 0.97), y))
	prof.append_array(PackedVector2Array([
		Vector2(0.58 * L.shoulder_w + 0.03 * s, neck_y + 0.01 * s),
		Vector2(rx * 0.98, hc.y - hh * 0.36), Vector2(rx * 0.9, hc.y - hh * 0.18)]))
	cm.weight_fn = wf([R.CHEST, R.NECK, R.HEAD], 5.0)
	cm.lathe(prof, col, sg(18), Transform3D(Basis.from_scale(Vector3(1.0, 1.0, zr_cloth)), Vector3.ZERO))
	rigid(R.HEAD)

func _build_hair_and_headwear(hc: Vector3, hh: float, rx: float, ry: float, rz: float, hair_col: Color) -> void:
	var hair: String = look.get("hair", "short")
	var hw: String = look.get("headwear", "none")
	var hcol: Color = look.get("headwear_col", Color(0.95, 0.94, 0.9))
	cm.wobble = 0.003 * s
	cm.wobble_freq = 9.0
	if hw in ["none", "cap", "headband"]:
		match hair:
			"short":
				cm.ellipsoid(hc + Vector3(0, hh * 0.05, rz * 0.07), Vector3(rx * 1.06, ry * 1.02, rz * 1.06), hair_col, sg(16), sg(10), Basis.IDENTITY, 0.48)
			"curly":
				var rng := RandomNumberGenerator.new()
				rng.seed = 77
				for k in int(22 * q) + 6:
					var a := rng.randf_range(0, TAU)
					var b := rng.randf_range(0.0, 1.25)
					var d := Vector3(cos(a) * sin(b), cos(b), sin(a) * sin(b))
					if d.z < -0.35 and d.y < 0.55:
						continue
					cm.sphere(hc + d * Vector3(rx, ry, rz) * 0.98 + Vector3(0, hh * 0.04, 0), hh * rng.randf_range(0.12, 0.17), hair_col.lightened(rng.randf_range(0.0, 0.08)), 7, 5)
			"long":
				cm.ellipsoid(hc + Vector3(0, hh * 0.04, rz * 0.08), Vector3(rx * 1.08, ry * 1.04, rz * 1.08), hair_col, sg(16), sg(10), Basis.IDENTITY, 0.4)
				cm.capsule(hc + Vector3(0, 0.0, rz * 0.5), hc + Vector3(0, -hh * 0.9, rz * 0.45), rx * 0.85, rx * 0.6, hair_col, sg(12), 3)
	match hw:
		"cap":
			cm.ellipsoid(hc + Vector3(0, hh * 0.17, rz * 0.06), Vector3(rx * 1.1, ry * 0.8, rz * 1.1), hcol, sg(16), sg(8), Basis.IDENTITY, 0.5)
		"turban", "turban_big":
			var big := 1.25 if hw == "turban_big" else 1.0
			var ty := hc.y + hh * 0.2
			for k in 3:
				var rr := rx * (1.08 + 0.06 * big - k * 0.07)
				cm.torus(Vector3(0, ty + k * hh * 0.11 * big, rz * 0.03), rr, hh * 0.085 * big, hcol.lightened(0.04 * k), sg(18), 7, Basis(Vector3.RIGHT, deg_to_rad(-6.0 + k * 3.0)) * Basis.from_scale(Vector3(1.0, 1.0, rz / rx)))
			cm.ellipsoid(Vector3(0, ty + hh * 0.2 * big, rz * 0.04), Vector3(rx * 0.95, hh * 0.28 * big, rz * 0.98), hcol, sg(14), sg(8))
			if look.get("turban_gem", false):
				cm.gloss = 1.0
				cm.ellipsoid(Vector3(0, ty + hh * 0.08, hc.z - rz * 1.13), Vector3(0.026, 0.034, 0.02) * s, Color(0.8, 0.15, 0.2), 8, 6)
				cm.gloss = 0.0
		"kufiya", "hood":
			var sh_y: float = P[R.UARM_L].y
			_drape(hc, hh, rx, hcol, sh_y - 0.02 * s, prof_r(shell_prof, sh_y - 0.02 * s) + 0.05 * s)
			_cowl(hc, hh, rx, ry, rz, hcol, 0.78 if hw == "kufiya" else 0.84, 1.0)
			if hw == "kufiya":
				for k in 2:
					cm.torus(Vector3(0, hc.y + hh * (0.3 + k * 0.075), rz * 0.12), rx * 1.12, hh * 0.036, Color(0.1, 0.08, 0.08), sg(16), 5, Basis.from_scale(Vector3(1.0, 1.0, rz / rx * 1.04)))
			if look.get("mask", false):
				cm.ellipsoid(hc + Vector3(0, -hh * 0.25, -rz * 0.42), Vector3(rx * 1.0, hh * 0.3, rz * 0.74), hcol.darkened(0.1), sg(14), sg(8))
		"hijab":
			var chest_y: float = P[R.CHEST].y
			_drape(hc, hh, rx, hcol, chest_y + 0.01 * s, prof_r(shell_prof, chest_y) + 0.035 * s)
			_cowl(hc, hh, rx, ry, rz, hcol, 0.8, 1.4)
		"helmet":
			var steel := Color(0.58, 0.6, 0.64)
			cm.gloss = 0.55
			var hp := PackedVector2Array()
			var ytop := 0.0
			for k in 8:
				var t := float(k) / 8.0
				var ang := t * PI * 0.5
				var rr := rx * 1.12 * cos(ang) * (1.0 - 0.15 * t * t)
				ytop = hc.y + hh * 0.05 + sin(ang) * ry * 1.05 + t * t * hh * 0.18
				hp.append(Vector2(rr, ytop))
			hp.append(Vector2(rx * 0.1, ytop + hh * 0.06))
			hp.append(Vector2(0.0, ytop + hh * 0.3))
			cm.lathe(hp, steel, sg(18), Transform3D(Basis.from_scale(Vector3(1.0, 1.0, rz / rx)), Vector3(0, 0, rz * 0.04)))
			cm.torus(Vector3(0, hc.y + hh * 0.07, rz * 0.04), rx * 1.12, hh * 0.035, Color(0.72, 0.55, 0.25), sg(18), 5, Basis.from_scale(Vector3(1.0, 1.0, rz / rx)))
			cm.capsule(Vector3(0, hc.y + hh * 0.12, hc.z - rz * 1.12), Vector3(0, hc.y - hh * 0.12, hc.z - rz * 1.1), 0.012 * s, 0.01 * s, steel, 6, 2)
			cm.gloss = 0.2
			# mail aventail around the neck (behind the face)
			var gap3 := deg_to_rad(125.0)
			var neck_y3: float = P[R.NECK].y
			cm.weight_fn = wf([R.NECK, R.HEAD, R.CHEST], 5.0)
			cm.lathe(PackedVector2Array([Vector2(L.shoulder_w * 0.95, neck_y3 - 0.05 * s), Vector2(rx * 1.15, hc.y - hh * 0.28), Vector2(rx * 1.12, hc.y + hh * 0.07)]), Color(0.45, 0.46, 0.5), sg(16), Transform3D(Basis.IDENTITY, Vector3(0, 0, rz * 0.06)), PackedColorArray(), TAU - gap3, false, false, -PI * 0.5 - gap3 * 0.5)
			rigid(R.HEAD)
			cm.gloss = 0.0
		"headband":
			cm.torus(Vector3(0, hc.y + hh * 0.2, rz * 0.02), rx * 1.05, hh * 0.04, hcol, sg(16), 5, Basis.from_scale(Vector3(1.0, 1.0, rz / rx)))
	cm.wobble = 0.0
	cm.weight_fn = Callable()
