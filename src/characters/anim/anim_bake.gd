class_name AnimBake
extends RefCounted
## Pose DSL and baking utilities for the shared humanoid animation library.
##
## A *pose* is a Dictionary: bone name -> Vector3 Euler angles in degrees
## (Godot YXZ order) relative to the identity rest. Optional entries:
##   "_hips": Vector3  offset of the hips bone from its rest position (metres, reference rig)
##   "_root": Vector3  root position (root motion, metres, reference rig)
## Rotation conventions (identity rests, model faces -Z):
##   +X swings a hanging limb forward (hip/shoulder flexion), knees flex with -X,
##   elbows flex with +X, spine/head +X leans back / looks up, +Y turns left,
##   +Z tilts left (spine) or raises the right arm/clavicle (left side mirrored).
## Keyframes: Array of [time, pose, ease]; ease shapes the segment ending at that key.

const R = preload("res://src/characters/humanoid_rig.gd")
const FPS := 30.0
const UPPER_BONES := ["spine", "chest", "neck", "head", "clavicle_L", "upperarm_L", "forearm_L", "hand_L", "clavicle_R", "upperarm_R", "forearm_R", "hand_R"]

static func q(v: Vector3) -> Quaternion:
	return Quaternion.from_euler(Vector3(deg_to_rad(v.x), deg_to_rad(v.y), deg_to_rad(v.z)))

static func merge(a: Dictionary, b: Dictionary) -> Dictionary:
	var r := a.duplicate()
	for k in b:
		r[k] = b[k]
	return r

static func add(a: Dictionary, b: Dictionary) -> Dictionary:
	## Adds Euler offsets (degrees) / hip offsets of b onto a.
	var r := a.duplicate()
	for k in b:
		r[k] = (r.get(k, Vector3.ZERO) as Vector3) + (b[k] as Vector3)
	return r

static func mirror(p: Dictionary) -> Dictionary:
	## Left/right mirror of a pose (about the YZ plane).
	var r := {}
	for k: String in p:
		var v: Vector3 = p[k]
		var nk := k
		if k.ends_with("_L"):
			nk = k.trim_suffix("_L") + "_R"
		elif k.ends_with("_R"):
			nk = k.trim_suffix("_R") + "_L"
		if k.begins_with("_"):
			r[nk] = Vector3(-v.x, v.y, v.z)
		else:
			r[nk] = Vector3(v.x, -v.y, -v.z)
	return r

static func ease_u(u: float, e: String) -> float:
	match e:
		"linear": return u
		"in": return u * u
		"in3": return u * u * u
		"out": return 1.0 - (1.0 - u) * (1.0 - u)
		"out3": return 1.0 - pow(1.0 - u, 3.0)
		"snap": return 1.0 - pow(1.0 - u, 4.0)
		"hold": return 0.0 if u < 1.0 else 1.0
		_: return u * u * (3.0 - 2.0 * u)

static func sample(keys: Array, t: float) -> Dictionary:
	## Evaluates the keyframe list at time t -> {bone: Quaternion, "_hips": Vector3, "_root": Vector3}
	var n := keys.size()
	var i := 0
	while i < n - 1 and t > float(keys[i + 1][0]):
		i += 1
	var k0: Array = keys[i]
	var k1: Array = keys[mini(i + 1, n - 1)]
	var t0: float = k0[0]
	var t1: float = k1[0]
	var u := 0.0 if t1 <= t0 else clampf((t - t0) / (t1 - t0), 0.0, 1.0)
	var e: String = k1[2] if k1.size() > 2 else "smooth"
	u = ease_u(u, e)
	var p0: Dictionary = k0[1]
	var p1: Dictionary = k1[1]
	var out := {}
	var names := {}
	for k in p0:
		names[k] = true
	for k in p1:
		names[k] = true
	for k: String in names:
		if k.begins_with("_"):
			out[k] = (p0.get(k, Vector3.ZERO) as Vector3).lerp(p1.get(k, Vector3.ZERO), u)
		else:
			out[k] = q(p0.get(k, Vector3.ZERO)).slerp(q(p1.get(k, Vector3.ZERO)), u)
	return out

static func bake(keys: Array, length: float, loop := false, root_motion := false) -> Animation:
	## Bakes a keyframe list into dense rotation/position tracks.
	var frames: Array = []
	var n := int(ceil(length * FPS))
	if not loop:
		n += 1
	for f in n:
		frames.append(sample(keys, minf(float(f) / FPS, length)))
	return frames_to_anim(frames, length, loop, root_motion)

static func frames_to_anim(frames: Array, length: float, loop: bool, root_motion: bool, fps := FPS) -> Animation:
	var anim := Animation.new()
	anim.length = length
	anim.loop_mode = Animation.LOOP_LINEAR if loop else Animation.LOOP_NONE
	var rig := R.ref_rig()
	var used := {}
	for fr: Dictionary in frames:
		for k in fr:
			used[k] = true
	var hips_rest: Vector3 = rig.bone_rest_offset(R.HIPS)
	for bi in R.BONES.size():
		var bname: String = R.BONES[bi][0]
		if bname == "root":
			continue
		if used.has(bname):
			var tr := anim.add_track(Animation.TYPE_ROTATION_3D)
			anim.track_set_path(tr, NodePath("Skeleton3D:" + bname))
			anim.track_set_interpolation_type(tr, Animation.INTERPOLATION_LINEAR)
			for f in frames.size():
				var fr: Dictionary = frames[f]
				anim.rotation_track_insert_key(tr, minf(f / fps, length), fr.get(bname, Quaternion.IDENTITY))
	if used.has("_hips"):
		var tr := anim.add_track(Animation.TYPE_POSITION_3D)
		anim.track_set_path(tr, NodePath("Skeleton3D:hips"))
		for f in frames.size():
			var fr: Dictionary = frames[f]
			anim.position_track_insert_key(tr, minf(f / fps, length), hips_rest + (fr.get("_hips", Vector3.ZERO) as Vector3))
	if root_motion:
		var tr := anim.add_track(Animation.TYPE_POSITION_3D)
		anim.track_set_path(tr, NodePath("Skeleton3D:root"))
		for f in frames.size():
			var fr: Dictionary = frames[f]
			anim.position_track_insert_key(tr, minf(f / fps, length), fr.get("_root", Vector3.ZERO))
	return anim

# -----------------------------------------------------------------------------
# Gait baking: IK-solved locomotion cycles with planted feet.
# -----------------------------------------------------------------------------
## Gait parameters (reference rig):
##   v (m/s), T (cycle s), duty, swing_h, bob, bob_sign (+1 walk / -1 run),
##   drop (hips lowering), lean (deg), yaw, roll, sway (m), arm_swing, arm_out,
##   elbow, elbow_var, chest_counter, heel_pitch, toe_pitch, width (extra stance width),
##   dir (Vector2 move direction in root space: (0,-1) forward), upper (pose override),
##   knee_out, head_bob.
const GAIT_DEFAULTS := {
	"v": 1.35, "T": 1.0, "duty": 0.6, "swing_h": 0.07, "bob": 0.022, "bob_sign": 1.0,
	"drop": 0.012, "lean": 3.0, "yaw": 7.0, "roll": 4.0, "sway": 0.018, "arm_swing": 20.0,
	"arm_out": 7.0, "elbow": 14.0, "elbow_var": 10.0, "chest_counter": 0.8, "heel_pitch": 14.0,
	"toe_pitch": -32.0, "heel_off": 0.55, "width": 0.015, "dir": Vector2(0, -1), "knee_out": 0.0,
	"head_bob": 2.0, "phase_off": 0.5, "pelvis_pitch": 0.0,
	"stagger": 0.0, "foot_yaw_l": 0.0, "foot_yaw_r": 0.0, "hips_yaw0": 0.0,
}

static func gait_frames(gp_in: Dictionary, frames_n := 30) -> Array:
	var gp := GAIT_DEFAULTS.duplicate()
	for k in gp_in:
		gp[k] = gp_in[k]
	var rig := R.ref_rig()
	var L := rig.lengths
	var s: float = L.scale
	var v: float = gp.v
	var T: float = gp.T
	var duty: float = gp.duty
	var D := v * T
	var Dd := D * duty
	var dir2: Vector2 = gp.dir
	var dir := Vector3(dir2.x, 0.0, dir2.y).normalized()
	var fwd_amt := clampf(-dir.z, -1.0, 1.0)   # 1 forward, -1 backward, 0 strafe
	var pitch_scale := maxf(fwd_amt, 0.0) + maxf(-fwd_amt, 0.0) * 0.35
	var ankle_h: float = rig.pos[R.FOOT_L].y
	var heel_off_z := 0.06 * s
	var ball_off_z := -0.12 * s
	var hips_rest: Vector3 = rig.pos[R.HIPS]
	var thigh_l: float = (rig.pos[R.SHIN_L] - rig.pos[R.THIGH_L]).length()
	var shin_l: float = (rig.pos[R.FOOT_L] - rig.pos[R.SHIN_L]).length()
	var out := []
	for f in frames_n:
		var ph := float(f) / frames_n
		var pose := {}
		var c0 := cos(TAU * (ph - duty * 0.5))
		# --- pelvis -----------------------------------------------------------------
		var bob: float = gp.bob * gp.bob_sign * (cos(2.0 * TAU * (ph - duty * 0.5)))
		var hips_off := Vector3(-gp.sway * c0 * absf(fwd_amt) - 0.0, -gp.drop + bob, 0.0)
		var yaw_d: float = -gp.yaw * cos(TAU * ph) * fwd_amt + gp.hips_yaw0
		var roll_d: float = -gp.roll * c0
		var pitch_d: float = -gp.lean * 0.35 + gp.pelvis_pitch
		var hips_basis := Basis.from_euler(Vector3(deg_to_rad(pitch_d), deg_to_rad(yaw_d), deg_to_rad(roll_d)))
		var hips_pos := hips_rest + hips_off
		pose["_hips"] = hips_off
		pose["hips"] = q(Vector3(pitch_d, yaw_d, roll_d))
		# --- legs ---------------------------------------------------------------------
		for side in [-1, 1]:
			var th := R.THIGH_L if side < 0 else R.THIGH_R
			var u: float = fposmod(ph - (0.0 if side < 0 else float(gp.phase_off)), 1.0)
			var contact: Vector3
			var lift := 0.0
			var pitch := 0.0
			if u < duty:
				var sst := u / duty
				contact = dir * Dd * (0.5 - sst)
				var ho: float = gp.heel_off
				if sst < 0.14:
					pitch = gp.heel_pitch * (1.0 - smoothstep(0.0, 0.14, sst))
				elif sst > ho:
					pitch = gp.toe_pitch * pow((sst - ho) / (1.0 - ho), 1.6)
			else:
				var w := (u - duty) / (1.0 - duty)
				var sm := w * w * (3.0 - 2.0 * w)
				contact = dir * Dd * (-0.5 + sm)
				lift = gp.swing_h * pow(sin(PI * pow(w, 0.85)), 1.2)
				# toe-off -> toes up mid swing -> heel strike
				if w < 0.35:
					pitch = lerpf(gp.toe_pitch, 8.0, smoothstep(0.0, 0.35, w))
				else:
					pitch = lerpf(8.0, gp.heel_pitch, smoothstep(0.35, 1.0, w))
			pitch *= pitch_scale
			var base_x: float = rig.pos[th].x + side * gp.width
			var p: Vector3 = Vector3(base_x, 0.0, -float(gp.stagger) if side < 0 else float(gp.stagger)) + contact
			var pr := deg_to_rad(pitch)
			var fyaw: float = deg_to_rad(float(gp.foot_yaw_l) if side < 0 else float(gp.foot_yaw_r))
			var yb := Basis(Vector3.UP, fyaw)
			var pivot_off := yb * (Vector3(0, 0, heel_off_z) if pitch >= 0.0 else Vector3(0, 0, ball_off_z))
			var ankle_rel := Vector3(0, ankle_h, 0) - pivot_off
			var ankle := p + pivot_off + (yb * Basis(Vector3.RIGHT, pr) * yb.inverse()) * ankle_rel + Vector3(0, lift, 0)
			var hip_joint: Vector3 = hips_pos + hips_basis * ((rig.pos[th] as Vector3) - (rig.pos[R.HIPS] as Vector3))
			var pole: Vector3 = yb * Vector3(side * float(gp.knee_out), 0, -1.0)
			var res := R.solve_two_bone(hip_joint, ankle, thigh_l, shin_l, pole, hips_basis)
			pose[R.BONES[th][0]] = (res[0] as Basis).get_rotation_quaternion()
			pose[R.BONES[th + 1][0]] = (res[1] as Basis).get_rotation_quaternion()
			var shin_g: Basis = res[3]
			var foot_g := yb * Basis(Vector3.RIGHT, pr)
			pose[R.BONES[th + 2][0]] = (shin_g.inverse() * foot_g).get_rotation_quaternion()
			# toes stay flat on the ground while the heel is raised in stance
			var toe := 0.0
			if u < duty and pitch < 0.0:
				toe = -pitch
			elif u >= duty:
				toe = 6.0
			pose[R.BONES[th + 3][0]] = q(Vector3(toe, 0, 0))
		# --- upper body -------------------------------------------------------------------
		var lean: float = gp.lean
		var chest_yaw: float = gp.yaw * gp.chest_counter * cos(TAU * ph) * fwd_amt
		var base_up := {
			"spine": Vector3(-lean * 0.45, -yaw_d * 0.4, -roll_d * 0.5),
			"chest": Vector3(-lean * 0.35, chest_yaw - yaw_d * 0.3, -roll_d * 0.3),
			"neck": Vector3(lean * 0.3, -chest_yaw * 0.5, 0),
			"head": Vector3(lean * 0.5 + gp.head_bob * cos(2.0 * TAU * ph), -chest_yaw * 0.4, 0),
		}
		var swing := cos(TAU * ph)
		var arm := {
			"clavicle_L": Vector3(0, 2.0 * swing * fwd_amt, 0), "clavicle_R": Vector3(0, 2.0 * swing * fwd_amt, 0),
			"upperarm_L": Vector3(-gp.arm_swing * swing * fwd_amt, 0, -gp.arm_out),
			"upperarm_R": Vector3(gp.arm_swing * swing * fwd_amt, 0, gp.arm_out),
			"forearm_L": Vector3(gp.elbow + gp.elbow_var * maxf(-swing * fwd_amt, 0.0), 0, 0),
			"forearm_R": Vector3(gp.elbow + gp.elbow_var * maxf(swing * fwd_amt, 0.0), 0, 0),
			"hand_L": Vector3(4, 0, 0), "hand_R": Vector3(4, 0, 0),
		}
		var up: Dictionary = merge(base_up, arm)
		if gp.has("upper"):
			# upper-body override (e.g. sword guard) with a little life from the gait
			var ov: Dictionary = gp.upper
			up = merge(base_up, ov)
			var oc: Variant = ov.get("chest", Vector3.ZERO)
			var os_: Variant = ov.get("spine", Vector3.ZERO)
			var add_c := q(Vector3(0, chest_yaw * 0.5, -roll_d * 0.3))
			var add_s := q(Vector3(-lean * 0.3, -yaw_d * 0.4, -roll_d * 0.5))
			up["chest"] = (oc if oc is Quaternion else q(oc)) * add_c
			up["spine"] = (os_ if os_ is Quaternion else q(os_)) * add_s
		for k in up:
			var val: Variant = up[k]
			pose[k] = val if val is Quaternion else q(val)
		out.append(pose)
	return out

static func bake_gait(gp: Dictionary) -> Animation:
	## One normalised cycle (length 1.0 s) so every cycle blends in phase.
	var frames := gait_frames(gp, 32)
	return frames_to_anim(frames, 1.0, true, false, 32.0)

static func gait_stride(gp: Dictionary) -> float:
	## Distance travelled per cycle (reference rig).
	return float(gp.get("v", 1.35)) * float(gp.get("T", 1.0))

# -----------------------------------------------------------------------------
# Action baking: torso Euler keys + IK feet (planted in animation space) + IK
# hands driven by sword grip position / blade direction.
# -----------------------------------------------------------------------------
## Extra key entries (all Vector3):
##   _fl/_fr   ankle ground position of the left/right foot (animation space, i.e. world
##             at the start of the action; root motion moves the body, not the feet)
##   _flr/_frr (pitch deg, yaw deg, lift m) of each foot
##   _hr/_hl   grip position of the right/left hand (root space)
##   _hrb/_hlb blade (thumb) direction of that hand, _hre/_hle edge hint, _hrp/_hlp elbow pole
##   _h2       x = 1: left hand joins the right hand on the grip (two-handed)

static func fk(pose: Dictionary) -> Array:
	## Global (root-space) transforms of every bone for a pose of Quaternions.
	var rig := R.ref_rig()
	var gl := []
	gl.resize(R.BONES.size())
	for i in R.BONES.size():
		var bname: String = R.BONES[i][0]
		var par: int = R.BONES[i][1]
		var rot: Quaternion = pose.get(bname, Quaternion.IDENTITY)
		var off := rig.bone_rest_offset(i)
		if i == R.HIPS:
			off += pose.get("_hips", Vector3.ZERO)
		var local := Transform3D(Basis(rot), off)
		gl[i] = local if par < 0 else (gl[par] as Transform3D) * local
	return gl

static func _key_pose(spec: Dictionary) -> Dictionary:
	var p := {}
	for k: String in spec:
		if k.begins_with("_"):
			p[k] = spec[k]
		else:
			p[k] = q(spec[k])
	return p

static func hand_basis(blade: Vector3, edge: Vector3) -> Basis:
	var z := -blade.normalized()
	var y := -(edge - z * edge.dot(z))
	if y.length_squared() < 1e-6:
		y = Vector3.UP - z * z.y
	y = y.normalized()
	var x := y.cross(z).normalized()
	return Basis(x, y, z)

static func _solve_arm(pose: Dictionary, gl: Array, side: int, grip: Vector3, blade: Vector3, edge: Vector3, pole: Vector3) -> void:
	var rig := R.ref_rig()
	var cl := R.CLAV_L if side < 0 else R.CLAV_R
	var ua := cl + 1
	var fa := cl + 2
	var hd := cl + 3
	var hb := hand_basis(blade, edge)
	var wrist := grip - hb * Vector3(0, -0.45 * rig.lengths.hand, -0.006)
	var l1: float = (rig.pos[fa] - rig.pos[ua]).length()
	var l2: float = (rig.pos[hd] - rig.pos[fa]).length()
	var shoulder: Vector3 = (gl[ua] as Transform3D).origin
	var res := R.solve_two_bone(shoulder, wrist, l1, l2, pole, (gl[cl] as Transform3D).basis)
	var ua_l: Basis = res[0]
	var fa_l: Basis = res[1]
	var fa_g: Basis = res[3]
	var hand_l := (fa_g.inverse() * hb).get_rotation_quaternion()
	# distribute wrist twist into the forearm (avoids candy-wrapper wrists)
	var tw := Quaternion(0.0, hand_l.y, 0.0, hand_l.w)
	if tw.length_squared() > 1e-8:
		tw = tw.normalized()
		var part := Quaternion.IDENTITY.slerp(tw, 0.6)
		fa_l = fa_l * Basis(part)
		hand_l = part.inverse() * hand_l
	pose[R.BONES[ua][0]] = ua_l.get_rotation_quaternion()
	pose[R.BONES[fa][0]] = fa_l.get_rotation_quaternion()
	pose[R.BONES[hd][0]] = hand_l

static func _solve_leg(pose: Dictionary, gl: Array, side: int, ground: Vector3, prm: Vector3, knee_out := 0.15) -> void:
	var rig := R.ref_rig()
	var th := R.THIGH_L if side < 0 else R.THIGH_R
	var s: float = rig.lengths.scale
	var ankle_h: float = rig.pos[R.FOOT_L].y
	var pr := deg_to_rad(prm.x)
	var yb := Basis(Vector3.UP, deg_to_rad(prm.y))
	var pivot_off := yb * (Vector3(0, 0, 0.06 * s) if pr >= 0.0 else Vector3(0, 0, -0.12 * s))
	var ankle_rel := Vector3(0, ankle_h, 0) - pivot_off
	var foot_g := yb * Basis(Vector3.RIGHT, pr)
	var ankle := ground + pivot_off + (yb * Basis(Vector3.RIGHT, pr) * yb.inverse()) * ankle_rel + Vector3(0, prm.z, 0)
	var hips_g: Transform3D = gl[R.HIPS]
	var hip_joint: Vector3 = (gl[th] as Transform3D).origin
	var l1: float = (rig.pos[th + 1] - rig.pos[th]).length()
	var l2: float = (rig.pos[th + 2] - rig.pos[th + 1]).length()
	var pole: Vector3 = yb * Vector3(side * knee_out, 0, -1.0)
	var res := R.solve_two_bone(hip_joint, ankle, l1, l2, pole, hips_g.basis)
	pose[R.BONES[th][0]] = (res[0] as Basis).get_rotation_quaternion()
	pose[R.BONES[th + 1][0]] = (res[1] as Basis).get_rotation_quaternion()
	var shin_g: Basis = res[3]
	pose[R.BONES[th + 2][0]] = (shin_g.inverse() * foot_g).get_rotation_quaternion()
	pose[R.BONES[th + 3][0]] = q(Vector3(maxf(-prm.x, 0.0) if prm.z < 0.01 else 4.0, 0, 0))

static func sample_action(keys: Array, prepared: Array, t: float) -> Dictionary:
	var n := keys.size()
	var i := 0
	while i < n - 1 and t > float(keys[i + 1][0]):
		i += 1
	var j := mini(i + 1, n - 1)
	var t0: float = keys[i][0]
	var t1: float = keys[j][0]
	var u := 0.0 if t1 <= t0 else clampf((t - t0) / (t1 - t0), 0.0, 1.0)
	var e: String = keys[j][2] if (keys[j] as Array).size() > 2 else "smooth"
	u = ease_u(u, e)
	var a: Dictionary = prepared[i]
	var b: Dictionary = prepared[j]
	var pose := {}
	var names := {}
	for k in a:
		names[k] = true
	for k in b:
		names[k] = true
	for k: String in names:
		if k.begins_with("__"):
			continue
		var va: Variant = a.get(k, b.get(k))
		var vb: Variant = b.get(k, a.get(k))
		if va is Quaternion:
			pose[k] = (va as Quaternion).slerp(vb, u)
		elif k in ["_hrb", "_hlb", "_hre", "_hle", "_hrp", "_hlp"]:
			pose[k] = (va as Vector3).slerp(vb, u)
		else:
			pose[k] = (va as Vector3).lerp(vb, u)
	var gl := fk(pose)
	var root: Vector3 = pose.get("_root", Vector3.ZERO)
	# feet
	for side in [-1, 1]:
		var kf := "_fl" if side < 0 else "_fr"
		if pose.has(kf):
			var prm: Vector3 = pose.get(kf + "r", Vector3.ZERO)
			_solve_leg(pose, gl, side, (pose[kf] as Vector3) - root, prm)
	# right hand (shoulder-relative spherical interpolation of the grip)
	if pose.has("_hr"):
		var rel: Vector3 = (a["__relR"] as Vector3).slerp(b["__relR"], u)
		var grip: Vector3 = (gl[R.UARM_R] as Transform3D).origin + rel
		var blade: Vector3 = pose["_hrb"]
		var edge: Vector3 = pose.get("_hre", Vector3.ZERO)
		var tip_a: Vector3 = a["__tipR"]
		var tip_b: Vector3 = b["__tipR"]
		var mv := tip_b - tip_a
		if mv.length() > 0.25 and i != j:
			edge = edge.lerp(mv.normalized(), clampf(mv.length() - 0.25, 0.0, 1.0))
		if edge.length_squared() < 1e-6:
			edge = Vector3.DOWN
		_solve_arm(pose, gl, 1, grip, blade, edge, pose.get("_hrp", Vector3(0.5, -0.4, 0.7)).normalized())
		var two: float = (pose.get("_h2", Vector3.ZERO) as Vector3).x
		if two > 0.01:
			var hb := hand_basis(blade, edge)
			var lgrip := grip - blade.normalized() * 0.1
			var lb := blade
			if two < 0.999 and pose.has("_hl"):
				var lrel: Vector3 = (a["__relL"] as Vector3).slerp(b["__relL"], u)
				lgrip = ((gl[R.UARM_L] as Transform3D).origin + lrel).lerp(lgrip, two)
				lb = (pose["_hlb"] as Vector3).slerp(blade, two)
			_solve_arm(pose, gl, -1, lgrip, lb, hb.y * -1.0 if two > 0.5 else pose.get("_hle", Vector3.DOWN), pose.get("_hlp", Vector3(-0.5, -0.4, 0.7)).normalized())
			pose.erase("_hl")
	if pose.has("_hl"):
		var lrel2: Vector3 = (a["__relL"] as Vector3).slerp(b["__relL"], u)
		var lgrip2: Vector3 = (gl[R.UARM_L] as Transform3D).origin + lrel2
		_solve_arm(pose, gl, -1, lgrip2, pose.get("_hlb", Vector3.FORWARD), pose.get("_hle", Vector3.DOWN), pose.get("_hlp", Vector3(-0.5, -0.4, 0.7)).normalized())
	# strip the IK helper entries (keep _hips/_root for the tracks)
	for k in pose.keys():
		if (k as String).begins_with("_") and k != "_hips" and k != "_root":
			pose.erase(k)
	return pose

static func prepare_keys(keys: Array) -> Array:
	## Converts Euler specs to quaternions and caches shoulder-relative hand targets.
	var out := []
	for key: Array in keys:
		var p := _key_pose(key[1])
		var gl := fk(p)
		if p.has("_hr"):
			p["__relR"] = (p["_hr"] as Vector3) - (gl[R.UARM_R] as Transform3D).origin
			p["__tipR"] = (p["_hr"] as Vector3) + (p.get("_hrb", Vector3.FORWARD) as Vector3).normalized() * 0.8
		if p.has("_hl"):
			p["__relL"] = (p["_hl"] as Vector3) - (gl[R.UARM_L] as Transform3D).origin
		out.append(p)
	return out

static func bake_action(keys: Array, length: float, loop := false, root_motion := false) -> Animation:
	var prepared := prepare_keys(keys)
	var frames := []
	var n := int(ceil(length * FPS))
	if not loop:
		n += 1
	for f in n:
		frames.append(sample_action(keys, prepared, minf(float(f) / FPS, length)))
	return frames_to_anim(frames, length, loop, root_motion)

static func pose_once(spec: Dictionary) -> Dictionary:
	## Resolves a single action pose (IK included) to bone Quaternions.
	var keys := [[0.0, spec], [1.0, spec]]
	return sample_action(keys, prepare_keys(keys), 0.0)
