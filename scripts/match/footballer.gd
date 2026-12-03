class_name Footballer
extends Node3D
## A footballer: free 360-degree movement with momentum, speed-matched gait animation
## (blend spaces with stride matching), strafing, lean, head tracking, contact-timed
## action clips (passes, shots, traps, tackles, saves...) with root-motion warping so
## the foot meets the ball, and close ball control (gait-synchronised dribble touches).

signal action_started(player, clip_name: StringName)
signal action_contact(player, clip_name: StringName)
signal action_finished(player)

enum State { MOVE, ACTION, DOWN }

const MODEL_SCENE := preload("res://assets/characters/footballer.glb")
const KIT_SHADER := preload("res://assets/shaders/kit.gdshader")
const TEX_DIR := "res://assets/characters/textures/"

# gait blend points: [speed (m/s), clip]
const FREE_POINTS := [[0.0, &"rb_idle_breathe"], [1.01, &"rb_walk"], [1.5, &"rb_walk_fast"], [2.41, &"rb_jog"], [3.07, &"rb_run"], [4.85, &"lp_jog"], [6.46, &"lp_sprint"]]
const BALL_POINTS := [[0.0, &"rb_idle_breathe"], [1.01, &"rb_walk"], [2.41, &"rb_jog"], [3.23, &"lp_dribble"], [4.85, &"lp_jog"], [6.46, &"lp_sprint"]]
const STRAFE_CLIPS := [&"lp_dribble", &"lp_dribble_fl", &"lp_dribble_fr", &"lp_dribble_bl", &"lp_dribble_br"]
const STRAFE_STRIDE := 1.56
const RIGHT_TOUCH_PHASE := 0.9
const LEFT_TOUCH_PHASE := 0.4

static var _textures := {}

# ---------------------------------------------------------------- identity
var team := 0
var slot := 0
var role := "CM"
var number := 7
var display_name := ""
var keeper := false
var pdata: Dictionary = {}
var yellow_cards := 0
var sent_off := false
var controlled := false      # driven by the human controller this tick
# attributes 0..1
var pace := 0.7
var accel := 0.7
var agility := 0.7
var dribbling := 0.7
var passing := 0.7
var shooting := 0.7
var shot_power := 0.7
var defending := 0.6
var physical := 0.7
var keeping := 0.2

# ---------------------------------------------------------------- refs
var ball: Ball
var game  # Match node (duck typed)

# ---------------------------------------------------------------- kinematics
var vel := Vector3.ZERO
var facing := 0.0
var yaw_rate := 0.0
var state := State.MOVE

# movement request (set every tick by the human / AI controller)
var want_dir := Vector3.ZERO
var want_speed := 0.0
var want_face := Vector3.ZERO
var want_strafe := false
var sprint := false

# gait
var phase := 0.0
var gait_rate := 0.4
var anim_speed := 0.0
var _has_ball_w := 0.0
var _strafe_w := 0.0
var _strafe_pos := Vector2.ZERO
var _lean := 0.0
var _pitch := 0.0
var _prev_speed := 0.0

# dribbling
var touch_cooldown := 0.0
var _next_touch_foot := 1   # 1 right, -1 left
var _touch_skip := 0
var control_lost_timer := 0.0
var tight_control := false   # keep the ball close (button held / pressure)

# action
var act_clip: AnimLib.Clip
var act_time := 0.0
var act_end := 0.0
var act_origin := Vector3.ZERO
var act_psi := 0.0
var act_yaw_extra := 0.0
var act_yaw_from := 0.0
var act_warp := Vector3.ZERO
var act_warp_until := 0.0
var act_t0 := 0.0
var act_speed := 1.0
var act_contact_done := false
var act_on_contact := Callable()
var act_cancel_after := 1e9
var act_kind := ""
var act_down_after := false
var act_lock_ball := false
var down_timer := 0.0

# visuals
var model: Node3D
var skeleton: Skeleton3D
var anim_player: AnimationPlayer
var tree: AnimationTree
var body_mat: ShaderMaterial
var _act_nodes: Array = []
var _act_slot := 0
var _act_mix := 0.0
var _full := 0.0
var _full_target := 0.0
var _full_speed := 8.0
var _look: Node
var _idle_dur := 2.7
var _free_pts: Array = []
var _ball_pts: Array = []
var _head_variant := "A"


# =====================================================================
# setup
# =====================================================================

func setup(p_team: int, p_slot: int, data: Dictionary, kit: Dictionary, p_ball: Ball, p_game) -> void:
	team = p_team
	slot = p_slot
	ball = p_ball
	game = p_game
	pdata = data
	role = data.get("role", "CM")
	number = data.get("number", 7)
	display_name = data.get("name", "Player")
	keeper = role == "GK"
	var s: Dictionary = data.get("stats", {})
	pace = s.get("pace", 70) / 100.0
	accel = s.get("accel", s.get("pace", 70)) / 100.0
	agility = s.get("agility", 70) / 100.0
	dribbling = s.get("dribbling", 65) / 100.0
	passing = s.get("passing", 65) / 100.0
	shooting = s.get("shooting", 60) / 100.0
	shot_power = s.get("power", 70) / 100.0
	defending = s.get("defending", 55) / 100.0
	physical = s.get("physical", 65) / 100.0
	keeping = s.get("keeping", 20) / 100.0
	_head_variant = data.get("head", "A")
	_build_visual(kit, data)
	_build_anim_tree()


static func _tex(n: String) -> Texture2D:
	if not _textures.has(n):
		_textures[n] = load(TEX_DIR + n)
	return _textures[n]


func _build_visual(kit: Dictionary, data: Dictionary) -> void:
	model = MODEL_SCENE.instantiate()
	model.name = "Model"
	add_child(model)
	skeleton = model.find_child("Skeleton3D", true, false)
	var body: MeshInstance3D = skeleton.get_node("Body")
	var head_a: MeshInstance3D = skeleton.get_node("Head_A")
	var head_b: MeshInstance3D = skeleton.get_node("Head_B")
	var hair_b: MeshInstance3D = skeleton.get_node("Hair_B")
	body_mat = ShaderMaterial.new()
	body_mat.shader = KIT_SHADER
	body_mat.set_shader_parameter("tex_skin", _tex("body_skin.png"))
	body_mat.set_shader_parameter("tex_normal", _tex("body_normal.png"))
	body_mat.set_shader_parameter("tex_mask_a", _tex("body_mask_a.png"))
	body_mat.set_shader_parameter("tex_mask_b", _tex("body_mask_b.png"))
	body_mat.set_shader_parameter("tex_digits", _tex("digits.png"))
	apply_kit(kit)
	body.material_override = body_mat
	var tint: Color = data.get("skin_tint", Color(1, 1, 1))
	if _head_variant == "B":
		head_a.visible = false
		var hm := StandardMaterial3D.new()
		hm.albedo_texture = _tex("head_b_color.png")
		hm.normal_enabled = true
		hm.normal_texture = _tex("head_b_normal.png")
		hm.roughness = 0.62
		hm.albedo_color = tint
		head_b.material_override = hm
		var hair := StandardMaterial3D.new()
		hair.albedo_texture = _tex("hair_b.png")
		hair.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
		hair.alpha_scissor_threshold = 0.45
		hair.alpha_antialiasing_mode = BaseMaterial3D.ALPHA_ANTIALIASING_ALPHA_TO_COVERAGE
		hair.cull_mode = BaseMaterial3D.CULL_DISABLED
		hair.roughness = 0.75
		hair_b.material_override = hair
		body_mat.set_shader_parameter("skin_tint", Color(0.87, 0.82, 0.72) * tint)
	else:
		head_b.visible = false
		hair_b.visible = false
		var hm2 := StandardMaterial3D.new()
		hm2.albedo_texture = _tex("head_a_color.png")
		hm2.normal_enabled = true
		hm2.normal_texture = _tex("head_a_normal.png")
		hm2.roughness = 0.62
		hm2.albedo_color = tint
		head_a.material_override = hm2
		body_mat.set_shader_parameter("skin_tint", tint)
	# head tracking (look at the ball)
	if ClassDB.class_exists("LookAtModifier3D") and ball != null:
		var la = ClassDB.instantiate("LookAtModifier3D")
		la.set("bone_name", "Head")
		la.set("forward_axis", 2)            # +Y of the Biped head bone points forward
		la.set("primary_rotation_axis", 0)   # yaw around the bone's X (up) axis
		la.set("use_angle_limitation", true)
		la.set("symmetry_limitation", true)
		la.set("primary_limit_angle", deg_to_rad(140.0))
		la.set("primary_damp_threshold", 0.5)
		la.set("secondary_limit_angle", deg_to_rad(70.0))
		la.set("secondary_damp_threshold", 0.6)
		la.set("duration", 0.25)
		la.set("influence", 0.75)
		skeleton.add_child(la)
		la.set("target_node", la.get_path_to(ball))
		_look = la


func apply_kit(kit: Dictionary) -> void:
	for k in ["shirt_a", "shirt_b", "sleeve_col", "shorts_a", "shorts_b", "socks_a", "socks_b", "trim_col", "boots_col", "number_fill", "number_outline"]:
		if kit.has(k):
			body_mat.set_shader_parameter(k, kit[k])
	body_mat.set_shader_parameter("stripes", kit.get("stripes", 0.0))
	body_mat.set_shader_parameter("sock_hoops", kit.get("sock_hoops", 0.0))
	body_mat.set_shader_parameter("shorts_accent", kit.get("shorts_accent", 0.0))
	body_mat.set_shader_parameter("number", number)


# =====================================================================
# animation tree
# =====================================================================

static func _loop_node(clip: StringName, offset := 0.0) -> AnimationNodeAnimation:
	var a := AnimationNodeAnimation.new()
	a.animation = clip
	a.use_custom_timeline = true
	a.timeline_length = 1.0
	a.stretch_time_scale = true
	a.start_offset = offset
	a.loop_mode = Animation.LOOP_LINEAR
	return a


func _build_anim_tree() -> void:
	var lib := AnimLib.library()
	anim_player = AnimationPlayer.new()
	anim_player.name = "AnimationPlayer"
	model.add_child(anim_player)
	anim_player.add_animation_library(&"", lib)
	var idle_clip := AnimLib.clip(&"rb_idle_breathe")
	if idle_clip:
		_idle_dur = idle_clip.duration

	var bt := AnimationNodeBlendTree.new()
	var free := AnimationNodeBlendSpace1D.new()
	free.sync = true
	free.min_space = 0.0
	free.max_space = 10.0
	for p in FREE_POINTS:
		free.add_blend_point(_loop_node(p[1]), p[0], -1, StringName(p[1]))
		_free_pts.append(_gait_point(p[0], p[1]))
	var withball := AnimationNodeBlendSpace1D.new()
	withball.sync = true
	withball.min_space = 0.0
	withball.max_space = 10.0
	for p in BALL_POINTS:
		withball.add_blend_point(_loop_node(p[1]), p[0], -1, StringName(p[1]))
		_ball_pts.append(_gait_point(p[0], p[1]))
	var strafe := AnimationNodeBlendSpace2D.new()
	strafe.sync = true
	strafe.min_space = Vector2(-1.2, -1.2)
	strafe.max_space = Vector2(1.2, 1.2)
	strafe.add_blend_point(_loop_node(&"rb_idle_breathe"), Vector2.ZERO, -1, &"idle")
	for cn in STRAFE_CLIPS:
		var c := AnimLib.clip(cn)
		if c:
			strafe.add_blend_point(_loop_node(cn), Vector2(c.move_dir.x, c.move_dir.z), -1, cn)
	var ballmix := AnimationNodeBlend2.new()
	ballmix.sync = true
	var strafemix := AnimationNodeBlend2.new()
	strafemix.sync = true
	var gait_ts := AnimationNodeTimeScale.new()
	bt.add_node(&"free", free, Vector2(0, 0))
	bt.add_node(&"ball", withball, Vector2(0, 150))
	bt.add_node(&"strafe", strafe, Vector2(0, 300))
	bt.add_node(&"ballmix", ballmix, Vector2(250, 50))
	bt.add_node(&"strafemix", strafemix, Vector2(450, 150))
	bt.add_node(&"gait_ts", gait_ts, Vector2(650, 150))
	bt.connect_node(&"ballmix", 0, &"free")
	bt.connect_node(&"ballmix", 1, &"ball")
	bt.connect_node(&"strafemix", 0, &"ballmix")
	bt.connect_node(&"strafemix", 1, &"strafe")
	bt.connect_node(&"gait_ts", 0, &"strafemix")
	# two action slots for cross-fading consecutive actions
	for i in 2:
		var an := AnimationNodeAnimation.new()
		an.animation = &"rb_idle_breathe"
		an.loop_mode = Animation.LOOP_NONE
		var seek := AnimationNodeTimeSeek.new()
		var ts := AnimationNodeTimeScale.new()
		var sfx := "ab"[i]
		bt.add_node(StringName("act_" + sfx), an, Vector2(0, 450 + i * 150))
		bt.add_node(StringName("seek_" + sfx), seek, Vector2(200, 450 + i * 150))
		bt.add_node(StringName("ts_" + sfx), ts, Vector2(400, 450 + i * 150))
		bt.connect_node(StringName("seek_" + sfx), 0, StringName("act_" + sfx))
		bt.connect_node(StringName("ts_" + sfx), 0, StringName("seek_" + sfx))
		_act_nodes.append(an)
	var actmix := AnimationNodeBlend2.new()
	var full := AnimationNodeBlend2.new()
	full.sync = true
	bt.add_node(&"actmix", actmix, Vector2(600, 500))
	bt.add_node(&"full", full, Vector2(850, 300))
	bt.connect_node(&"actmix", 0, &"ts_a")
	bt.connect_node(&"actmix", 1, &"ts_b")
	bt.connect_node(&"full", 0, &"gait_ts")
	bt.connect_node(&"full", 1, &"actmix")
	bt.connect_node(&"output", 0, &"full")

	tree = AnimationTree.new()
	tree.name = "AnimationTree"
	model.add_child(tree)
	tree.root_node = NodePath("..")
	tree.anim_player = tree.get_path_to(anim_player)
	tree.tree_root = bt
	tree.root_motion_track = NodePath("Armature/Skeleton3D:Root")
	tree.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	tree.active = true
	_set_param("free/blend_position", 0.0)
	_set_param("ball/blend_position", 0.0)
	_set_param("ballmix/blend_amount", 0.0)
	_set_param("strafemix/blend_amount", 0.0)
	_set_param("gait_ts/scale", 1.0 / _idle_dur)
	_set_param("ts_a/scale", 1.0)
	_set_param("ts_b/scale", 1.0)
	_set_param("actmix/blend_amount", 0.0)
	_set_param("full/blend_amount", 0.0)
	phase = randf()
	tree.advance(phase * _idle_dur)


func _gait_point(spd: float, clip_name: StringName) -> Vector2:
	# (speed, stride) - for idle the "stride" encodes the natural cycle rate
	var c := AnimLib.clip(clip_name)
	if c == null:
		return Vector2(spd, 1.0)
	if spd <= 0.0:
		return Vector2(0.0, c.duration)
	return Vector2(spd, c.stride if c.stride > 0.0 else spd * c.duration)


func _set_param(p: String, v) -> void:
	tree.set("parameters/" + p, v)


## cycle rate (cycles per second) for a speed on a gait point list
func _cycle_rate(pts: Array, s: float) -> float:
	var idle_rate: float = 1.0 / (pts[0] as Vector2).y
	if s <= 0.001:
		return idle_rate
	for i in range(1, pts.size()):
		var p: Vector2 = pts[i]
		if s <= p.x:
			var q: Vector2 = pts[i - 1]
			var w := (s - q.x) / maxf(1e-4, p.x - q.x)
			if i == 1:
				return lerpf(idle_rate, p.x / p.y, w)
			var stride := lerpf(q.y, p.y, w)
			return s / stride
	var last: Vector2 = pts[pts.size() - 1]
	return s / last.y


# =====================================================================
# queries
# =====================================================================

func forward() -> Vector3:
	return Vector3(sin(facing), 0.0, cos(facing))


func left() -> Vector3:
	return Vector3(cos(facing), 0.0, -sin(facing))


func to_local_dir(v: Vector3) -> Vector3:
	return Vector3(v.dot(left()), v.y, v.dot(forward()))


func to_world_dir(v: Vector3, yaw := INF) -> Vector3:
	var y := facing if yaw == INF else yaw
	return Basis(Vector3.UP, y) * v


func has_ball() -> bool:
	return ball != null and ball.owner_player == self


func speed() -> float:
	return Vector2(vel.x, vel.z).length()


## horizontal direction of travel (facing when standing)
func run_dir() -> Vector3:
	var s := speed()
	return Vector3(vel.x, 0.0, vel.z) / s if s > 0.3 else forward()


func top_speed(sprinting := true) -> float:
	var s := 6.9 + 1.9 * pace if sprinting else 4.7 + 0.5 * pace
	if keeper:
		s *= 0.9
	if has_ball():
		s *= 0.86 + 0.1 * dribbling
	return s


func busy() -> bool:
	return state != State.MOVE


func can_act() -> bool:
	# a paused clip (act_speed 0) is a holding pose, e.g. a throw-in wind-up
	return state == State.MOVE or (state == State.ACTION and (act_time >= act_cancel_after or act_speed == 0.0))


## body mass (kg) used for momentum: player-player bumps, acceleration
func body_mass() -> float:
	return 68.0 + 18.0 * physical


## rough time (s) to run to a point from the current state
func time_to_reach(p: Vector3, run_speed := -1.0) -> float:
	var d := Vector3(p.x - position.x, 0.0, p.z - position.z)
	var dist := d.length()
	if dist < 0.01:
		return 0.0
	var top := run_speed if run_speed > 0.0 else top_speed(true)
	var dirv := d / dist
	var v0 := vel.dot(dirv)
	var a := (4.6 + 2.6 * accel) * clampf(80.0 / body_mass(), 0.85, 1.12)
	var turn_pen := 0.0
	var spd := speed()
	if spd > 1.0:
		var ang := acos(clampf(vel.normalized().dot(dirv), -1.0, 1.0))
		# a body at speed has to brake / curve round before it can head the other way
		turn_pen = ang / PI * (0.2 + spd * 0.1)
	if state != State.MOVE:
		turn_pen += maxf(0.0, act_end - act_time) * 0.8
	v0 = maxf(v0, 0.0)
	# accelerate from v0 to top, then cruise
	var t_acc := (top - v0) / a
	var d_acc := (v0 + top) * 0.5 * t_acc
	if d_acc >= dist:
		# solve dist = v0 t + a t^2 / 2
		var t := (-v0 + sqrt(v0 * v0 + 2.0 * a * dist)) / a
		return t + turn_pen
	return t_acc + (dist - d_acc) / top + turn_pen


# =====================================================================
# per-tick update (called by the match in _physics_process order)
# =====================================================================

func physics_tick(dt: float) -> void:
	match state:
		State.MOVE:
			_move_tick(dt)
		State.ACTION:
			_action_tick(dt)
		State.DOWN:
			_down_tick(dt)
	position.y = 0.0
	rotation = Vector3(0.0, facing, 0.0)
	if has_ball() and state == State.MOVE:
		_dribble_tick(dt)
	_anim_tick(dt)


## Locomotion of a ~70-86 kg body: a sprint start follows a = (v_max - v) / tau
## capped by the leg force, braking takes a couple of steps, and the direction of
## travel can only bend as fast as the studs grip (lateral acceleration of about
## 1 g): at speed a player curves round or plants a foot and brakes before
## cutting, slowly he can step off in any direction. With the ball the run is
## shaped by the ball too (he goes after a ball that has run ahead of him).
func _move_tick(dt: float) -> void:
	var top := top_speed(sprint)
	var ts := clampf(want_speed, 0.0, top) if want_dir != Vector3.ZERO else 0.0
	var tdir := want_dir
	if has_ball() and not want_strafe:
		var st := _dribble_steer(tdir, ts)
		tdir = st[0]
		ts = st[1]
	vel = _locomote(Vector3(vel.x, 0.0, vel.z), tdir, ts, dt, want_strafe)
	position += vel * dt
	# facing
	var spd := speed()
	var face_dir := vel / spd if spd > 0.05 else forward()
	if want_strafe and want_face != Vector3.ZERO:
		face_dir = want_face
	elif spd < 0.3:
		face_dir = want_face if want_face != Vector3.ZERO else (tdir if ts > 0.05 and tdir != Vector3.ZERO else forward())
	var target_yaw := atan2(face_dir.x, face_dir.z)
	var dy := angle_difference(facing, target_yaw)
	var ag := 0.8 + 0.4 * agility
	var face_rate := lerpf(13.0, 7.0, clampf(spd / 8.0, 0.0, 1.0)) * ag
	if want_strafe:
		face_rate = 6.0
	var step := clampf(dy, -face_rate * dt, face_rate * dt)
	facing = wrapf(facing + step, -PI, PI)
	yaw_rate = lerpf(yaw_rate, step / dt, 1.0 - exp(-10.0 * dt))


## one step of the body's horizontal velocity towards running in `tdir` at `ts`
func _locomote(v: Vector3, tdir: Vector3, ts: float, dt: float, strafe: bool) -> Vector3:
	var spd := Vector2(v.x, v.z).length()
	var cur_dir := v / spd if spd > 0.05 else forward()
	if tdir == Vector3.ZERO or ts <= 0.05:
		tdir = cur_dir
		ts = 0.0
	var top := maxf(top_speed(sprint), ts)
	var mass_f := clampf(80.0 / body_mass(), 0.85, 1.12)
	var ang := _signed_angle(cur_dir, tdir)
	var a_lat := (7.5 + 4.5 * agility) * ((0.92 + 0.08 * dribbling) if has_ball() else 1.0)
	var max_turn := minf(a_lat / maxf(spd, 0.6), 10.0 + 4.0 * agility)
	var brake := (6.5 + 4.0 * agility) * mass_f
	var new_dir := cur_dir
	if strafe:
		# side-steps and back-pedalling: short quick steps, little momentum
		max_turn = maxf(max_turn * 1.7, 4.5)
		new_dir = tdir if spd < 1.0 else cur_dir.rotated(Vector3.UP, clampf(ang, -max_turn * dt, max_turn * dt))
		if spd < ts:
			spd = minf(ts, spd + (6.0 + 3.0 * agility) * dt)
		else:
			spd = maxf(ts, spd - brake * 1.2 * dt)
	elif absf(ang) > 1.25 and spd > 3.5:
		# sharp change of direction at speed: plant the foot and brake, then cut
		spd = maxf(0.0, spd - brake * 1.2 * dt)
		new_dir = cur_dir.rotated(Vector3.UP, clampf(ang, -max_turn * dt, max_turn * dt))
	else:
		if spd < 0.9:
			# from (almost) standing: step off in any direction
			new_dir = tdir if ts > 0.0 else cur_dir
		else:
			new_dir = cur_dir.rotated(Vector3.UP, clampf(ang, -max_turn * dt, max_turn * dt))
			# bending the run costs pace
			ts *= 1.0 - 0.3 * clampf(absf(ang) / PI, 0.0, 1.0)
		if spd < ts:
			# sprint start: a = (v_max - v) / tau, limited by the push of the legs
			var tau := 1.15 - 0.4 * accel
			var a_cap := (5.2 + 3.2 * accel) * mass_f
			spd = minf(ts, spd + minf(a_cap, (top + 0.8 - spd) / tau) * dt)
		else:
			spd = maxf(ts, spd - brake * dt)
	return new_dir * spd


## where the run the controller asked for (want_dir / want_speed) takes the
## player in `t` seconds: [position, velocity]
func predict_run(t: float) -> Array:
	var p := position
	var v := Vector3(vel.x, 0.0, vel.z)
	var ts := clampf(want_speed, 0.0, top_speed(sprint)) if want_dir != Vector3.ZERO else 0.0
	var n := maxi(1, int(ceil(t / 0.04)))
	var h := t / float(n)
	for i in n:
		v = _locomote(v, want_dir, ts, h, want_strafe)
		p += v * h
	p.y = 0.0
	return [p, v]


func _signed_angle(a: Vector3, b: Vector3) -> float:
	return atan2(a.x * b.z - a.z * b.x, a.x * b.x + a.z * b.z) * -1.0


# =====================================================================
# animation update
# =====================================================================

func _anim_tick(dt: float) -> void:
	var spd := speed()
	var target_ball := 1.0 if has_ball() else 0.0
	_has_ball_w = move_toward(_has_ball_w, target_ball, dt * 4.0)
	var strafing := want_strafe and state == State.MOVE
	_strafe_w = move_toward(_strafe_w, 1.0 if strafing else 0.0, dt * 5.0)
	# in-place rotation: step the feet
	var rot_spd := absf(yaw_rate) * 0.45 if spd < 1.0 else 0.0
	var aspd := maxf(spd, minf(rot_spd, 1.2))
	anim_speed = lerpf(anim_speed, aspd, 1.0 - exp(-14.0 * dt))
	var lv := to_local_dir(vel)
	var sp := Vector2(lv.x, lv.z)
	if sp.length() > 0.01:
		sp = sp.normalized() * clampf(anim_speed / 2.2, 0.0, 1.0)
	_strafe_pos = _strafe_pos.lerp(sp, 1.0 - exp(-10.0 * dt))
	var r_free := _cycle_rate(_free_pts, anim_speed)
	var r_ball := _cycle_rate(_ball_pts, anim_speed)
	var r_fwd := lerpf(r_free, r_ball, _has_ball_w)
	var r_str := maxf(1.0 / _idle_dur, anim_speed / STRAFE_STRIDE)
	gait_rate = lerpf(r_fwd, r_str, _strafe_w)
	_set_param("free/blend_position", anim_speed)
	_set_param("ball/blend_position", anim_speed)
	_set_param("ballmix/blend_amount", _has_ball_w)
	_set_param("strafe/blend_position", _strafe_pos)
	_set_param("strafemix/blend_amount", _strafe_w)
	_set_param("gait_ts/scale", gait_rate)
	_full = move_toward(_full, _full_target, dt * _full_speed)
	_set_param("full/blend_amount", _full)
	_set_param("actmix/blend_amount", _act_mix)
	var prev_phase := phase
	phase = fmod(phase + gait_rate * dt, 1.0)
	_phase_events(prev_phase, phase)
	# lean into turns, pitch with acceleration
	var acc := (spd - _prev_speed) / maxf(dt, 1e-4)
	_prev_speed = spd
	var lean_t := clampf(-yaw_rate * spd * 0.028, -0.26, 0.26) if state == State.MOVE else 0.0
	var pitch_t := clampf(acc * 0.012, -0.08, 0.1) if state == State.MOVE else 0.0
	_lean = lerpf(_lean, lean_t, 1.0 - exp(-8.0 * dt))
	_pitch = lerpf(_pitch, pitch_t, 1.0 - exp(-6.0 * dt))
	model.rotation = Vector3(_pitch, 0.0, _lean)
	tree.advance(dt)


func _phase_events(prev: float, cur: float) -> void:
	var crossed_r := _crossed(prev, cur, RIGHT_TOUCH_PHASE)
	var crossed_l := _crossed(prev, cur, LEFT_TOUCH_PHASE)
	if (crossed_r or crossed_l) and has_ball() and state == State.MOVE:
		_foot_event(1 if crossed_r else -1)


static func _crossed(a: float, b: float, x: float) -> bool:
	if b >= a:
		return a < x and b >= x
	return a < x or b >= x


# =====================================================================
# dribbling
# =====================================================================
# The ball is never glued to the player: every touch is a real kick of the
# simulated ball, solved against its rolling resistance so that it rolls to the
# spot just in front of where his run (as the controller asked for it) takes
# him by the next touch. Touches follow the gait (one per step with tight
# control, when turning or slowing down; one per stride at a jog; a knock-on
# every other stride at a sprint). If the ball still runs on out of reach, the
# run is steered after it (_dribble_steer) until it can be played again.

## cycles of the gait between two touches
func _touch_interval_cycles() -> float:
	var s := speed()
	if tight_control or s < 2.6:
		return 0.5
	# changing direction or slowing down: the ball is played on every step
	var ts := clampf(want_speed, 0.0, top_speed(sprint)) if want_dir != Vector3.ZERO else 0.0
	if ts < s - 1.5:
		return 0.5
	if want_dir != Vector3.ZERO and absf(_signed_angle(run_dir(), want_dir)) > 0.45:
		return 0.5
	if s < 5.6:
		return 1.0
	return 2.0


func _foot_point(foot: int, ahead := 0.42) -> Vector3:
	# right foot is on the character's right (-x local)
	return position + forward() * ahead - left() * (0.11 * foot)


## how far from the foot the ball can be and still be played with this step
func touch_reach() -> float:
	return 0.62 + 0.06 * speed() + 0.12 * dribbling


func _foot_event(foot: int) -> void:
	if touch_cooldown > 0.0:
		return
	var interval := _touch_interval_cycles()
	if interval >= 1.0 and foot != 1:
		return  # one touch per stride, with the strong foot
	if interval >= 2.0:
		_touch_skip = (_touch_skip + 1) % 2
		if _touch_skip == 1:
			return
	var bp := ball.position
	if bp.y > 0.5:
		return
	var fp := _foot_point(foot)
	if Vector2(bp.x - fp.x, bp.z - fp.z).length() > touch_reach():
		return
	dribble_touch(foot, interval / maxf(gait_rate, 0.3))


## plays the ball so that it rolls to just in front of where the player will be
## at his next touch, `t_next` seconds from now
func dribble_touch(_foot: int, t_next: float) -> void:
	var t := clampf(t_next, 0.18, 1.3)
	var pr := predict_run(t)
	var fp: Vector3 = pr[0]
	var fv: Vector3 = pr[1]
	var fs := fv.length()
	var dir: Vector3
	if fs > 0.5:
		dir = fv / fs
	elif want_dir != Vector3.ZERO and want_speed > 0.2:
		dir = want_dir
	else:
		dir = forward()
	# how far in front of the body: close with tight control, knocked on at pace
	var pace_k := clampf(fs / 8.0, 0.0, 1.0)
	var lead := 0.42 + pace_k * ((0.15 if tight_control else 0.5) + (1.0 - dribbling) * 0.3)
	var target := fp + dir * lead
	var b := ball.position
	var dvec := Vector3(target.x - b.x, 0.0, target.z - b.z)
	var dist := dvec.length()
	var v0 := KickSolver.roll_speed_for_time(dist, t)
	var dirn := dvec / dist if dist > 1e-3 else dir
	# small imperfections: weaker dribblers, pace, sharp turns
	var s := speed()
	var turn := absf(_signed_angle(run_dir(), dir)) if s > 1.0 else 0.0
	var err := (1.0 - dribbling) * (0.02 + 0.01 * s + 0.05 * turn)
	dirn = dirn.rotated(Vector3.UP, randfn(0.0, err))
	v0 = maxf(0.0, v0 * (1.0 + randfn(0.0, err * 0.6)))
	var v := dirn * v0
	ball.kick(Vector3(v.x, 0.0, v.z), Vector3(v.z, 0.0, -v.x) / Ball.RADIUS, self)
	ball.owner_player = self
	touch_cooldown = 0.16
	if game and game.has_method("on_dribble_touch"):
		game.on_dribble_touch(self)


## With the ball the run is steered by it. While the ball is within playing
## distance the controller decides (the next touch takes the ball that way);
## once it has rolled on out of reach he goes after it first, at least as fast
## as it rolls, instead of stopping or turning away from it.
func _dribble_steer(tdir: Vector3, ts: float) -> Array:
	var b := ball.position
	if b.y > 0.8:
		return [tdir, ts]
	var rel := Vector3(b.x - position.x, 0.0, b.z - position.z)
	var dist := rel.length()
	var near := 0.42 + touch_reach() * 0.8
	if dist < near:
		return [tdir, ts]
	var bv := Vector3(ball.vel.x, 0.0, ball.vel.z)
	# meet it a little ahead of where it is now
	var t := clampf(dist / maxf(speed() + 1.0, 3.0), 0.1, 0.5)
	var aim := Vector3(b.x + bv.x * t - position.x, 0.0, b.z + bv.z * t - position.z)
	var ad := aim.length()
	if ad < 1e-3:
		return [tdir, ts]
	var chase := aim / ad
	var w := clampf((dist - near) / 0.6, 0.0, 1.0)
	var dir := chase
	if tdir != Vector3.ZERO and ts > 0.05:
		dir = (tdir * (1.0 - w) + chase * w).normalized()
	var need := maxf(0.0, bv.dot(chase)) + (dist - 0.6) * 2.2
	return [dir, maxf(ts, minf(need, top_speed(true)))]


func _dribble_tick(dt: float) -> void:
	touch_cooldown = maxf(0.0, touch_cooldown - dt)
	var b := ball.position
	var rel := Vector3(b.x - position.x, 0.0, b.z - position.z)
	var dist := rel.length()
	var s := speed()
	# lost it: the ball got away (deflection, heavy touch, up in the air)
	if dist > 4.5 or b.y > 1.8:
		control_lost_timer += dt
	else:
		control_lost_timer = 0.0
	if control_lost_timer > 0.45:
		release_ball()
		return
	if b.y > 0.45:
		return  # bouncing: let it come down
	var bv := Vector3(ball.vel.x, 0.0, ball.vel.z)
	# standing or walking: the ball is kept under the sole / inside of the foot
	var stand := position + forward() * 0.42
	var to_stand := Vector3(stand.x - b.x, 0.0, stand.z - b.z)
	if s < 1.4 and want_speed < 1.6 and to_stand.length() < 1.0:
		var desired := to_stand * 3.2 + Vector3(vel.x, 0.0, vel.z)
		ball.roll_with(bv.lerp(desired, 1.0 - exp(-7.0 * dt)))
		return
	# a ball drifting off the line of the run is nudged back by the next steps
	var rd := run_dir()
	var along := rel.dot(rd)
	var lateral := rel - rd * along
	if s > 1.0 and lateral.length() > 0.06 and along > -0.2 and dist < 2.0:
		ball.roll_with(bv - lateral * (1.5 + 2.5 * dribbling) * dt)
	# the ball ended up behind him (sharp turn): drag it round straight away
	if touch_cooldown <= 0.0 and rel.dot(forward()) < 0.1 and dist < 0.9:
		dribble_touch(1, 0.4)


## gain possession: settle the ball with a first touch. `first_touch_dir` is
## where the touch takes it (zero: into the run, or dead at the feet when the
## human leaves the stick alone); `quality` 0..1 (a fast or awkward ball, a
## weaker player: a heavier, less accurate touch)
func take_ball(first_touch_dir := Vector3.ZERO, quality := 1.0) -> void:
	ball.owner_player = self
	ball.touch(self)
	ball.held = false
	control_lost_timer = 0.0
	touch_cooldown = 0.12
	var dir := Vector3(first_touch_dir.x, 0.0, first_touch_dir.z)
	if dir.length() < 1e-3:
		dir = want_dir if want_speed > 0.2 and want_dir != Vector3.ZERO else forward()
	dir = dir.normalized()
	var t_next := 0.45
	var my_v := Vector3(vel.x, 0.0, vel.z)
	var target: Vector3
	var human = game.human if controlled and game != null else null
	if human != null and human.move_mag < 0.2:
		# the stick left alone: cushion it dead at the feet
		t_next = 0.35
		target = position + forward() * 0.5 + my_v * 0.25
	else:
		# a touch into his stride: he follows it at about his current pace; with
		# sprint held the human knocks it further on into space
		var run_s := maxf(maxf(0.0, my_v.dot(dir)), minf(want_speed, top_speed(sprint)) * 0.6)
		if human != null and human.sprint_held:
			run_s = maxf(run_s, top_speed(true) * 0.7)
			t_next = 0.6
		target = position + dir * (run_s * t_next + 0.6)
	var b := ball.position
	var dvec := Vector3(target.x - b.x, 0.0, target.z - b.z)
	var dist := dvec.length()
	var v0 := KickSolver.roll_speed_for_time(dist, t_next)
	var incoming := Vector3(ball.vel.x - vel.x, 0.0, ball.vel.z - vel.z).length()
	var err := (1.0 - quality) * clampf(incoming / 22.0, 0.0, 1.0)
	var dirn := (dvec / maxf(dist, 1e-3)).rotated(Vector3.UP, randfn(0.0, err * 0.6))
	v0 *= 1.0 + randf_range(-0.15, 0.6) * err
	var v := dirn * v0
	if ball.position.y > Ball.RADIUS + 0.05:
		# chest / thigh: the ball drops at his feet
		ball.vel = Vector3(v.x, minf(ball.vel.y, 0.0) * 0.2 - 0.5, v.z)
		ball.spin = Vector3.ZERO
	else:
		ball.vel = Vector3(v.x, 0.0, v.z)
		ball.spin = Vector3(v.z, 0.0, -v.x) / Ball.RADIUS
	ball.last_kick_time = ball.sim_time
	ball.owner_player = self


func release_ball() -> void:
	if ball.owner_player == self:
		ball.owner_player = null


# =====================================================================
# actions (clips with root motion + optional ball contact)
# =====================================================================

## Starts a clip. opts:
##  yaw_target  world yaw the clip's ball direction should face at contact (INF = none)
##  warp_to     world position the contact point should meet (Vector3.INF = none)
##  speed       playback speed, start (seconds into the clip), on_contact (Callable)
##  cancel      time after which movement input may cancel the clip
##  blend       fade-in time, kind (string tag), lock_ball (keep owner during wind-up)
func play_action(c: AnimLib.Clip, opts := {}) -> void:
	if c == null:
		return
	var start: float = opts.get("start", 0.0)
	act_clip = c
	act_time = start
	act_t0 = start
	act_speed = opts.get("speed", 1.0)
	act_end = c.duration
	act_contact_done = not c.has_contact() or start > c.contact_time
	act_on_contact = opts.get("on_contact", Callable())
	act_kind = opts.get("kind", c.type)
	act_down_after = c.out_state != ""
	act_lock_ball = opts.get("lock_ball", false)
	var r0 := c.root_at(start)
	var psi := facing - r0.z
	var yaw_extra := 0.0
	var yaw_target: float = opts.get("yaw_target", INF)
	if yaw_target != INF and c.ball_dir != Vector3.ZERO:
		yaw_extra = clampf(angle_difference(psi + c.ball_dir_angle, yaw_target), -0.75, 0.75)
	elif opts.has("yaw_extra"):
		yaw_extra = clampf(float(opts["yaw_extra"]), -1.0, 1.0)
	act_yaw_from = 0.0
	act_yaw_extra = yaw_extra
	act_psi = psi
	var rot := Basis(Vector3.UP, psi + yaw_extra)
	act_origin = position - rot * Vector3(r0.x, 0.0, r0.y)
	act_warp = Vector3.ZERO
	act_warp_until = maxf(c.contact_time, start + 0.05) if c.has_contact() else start + 0.2
	var warp_to: Vector3 = opts.get("warp_to", Vector3.INF)
	if warp_to != Vector3.INF and c.has_contact():
		var cp := act_origin + rot * Vector3(c.contact_pos.x, 0.0, c.contact_pos.z)
		var w := Vector3(warp_to.x - cp.x, 0.0, warp_to.z - cp.z)
		var max_w: float = opts.get("max_warp", 1.4)
		if w.length() > max_w:
			w = w.normalized() * max_w
		act_warp = w
	act_cancel_after = opts.get("cancel", (c.contact_time + 0.12) if c.has_contact() else c.duration * 0.75)
	state = State.ACTION
	# animation: alternate slots so consecutive actions cross-fade
	_act_slot = 1 - _act_slot
	var node: AnimationNodeAnimation = _act_nodes[_act_slot]
	node.animation = c.name
	var sfx := "ab"[_act_slot]
	_set_param("seek_" + sfx + "/seek_request", start)
	_set_param("ts_" + sfx + "/scale", act_speed)
	_act_mix = float(_act_slot)
	var blend: float = opts.get("blend", 0.12)
	_full_target = 1.0
	_full_speed = 1.0 / maxf(blend, 0.02)
	if _full > 0.5:
		# already in an action: quick cross-fade between the slots
		_full = 1.0
	action_started.emit(self, c.name)


func _act_pos(t: float) -> Vector3:
	var r := act_clip.root_at(t)
	var u := 1.0
	if act_warp_until > act_t0:
		u = clampf((t - act_t0) / (act_warp_until - act_t0), 0.0, 1.0)
		u = u * u * (3.0 - 2.0 * u)
	return act_origin + Basis(Vector3.UP, act_psi + act_yaw_extra) * Vector3(r.x, 0.0, r.y) + act_warp * u


func contact_world() -> Vector3:
	if act_clip == null or not act_clip.has_contact():
		return position
	var rot := Basis(Vector3.UP, act_psi + act_yaw_extra)
	var p := act_origin + rot * Vector3(act_clip.contact_pos.x, 0.0, act_clip.contact_pos.z) + act_warp
	p.y = act_clip.contact_pos.y
	return p


func _action_tick(dt: float) -> void:
	var prev := position
	act_time += dt * act_speed
	var p := _act_pos(act_time)
	position = p
	vel = (p - prev) / maxf(dt, 1e-4)
	vel.y = 0.0
	var r := act_clip.root_at(act_time)
	var u := 1.0
	if act_warp_until > act_t0:
		u = clampf((act_time - act_t0) / (act_warp_until - act_t0), 0.0, 1.0)
		u = u * u * (3.0 - 2.0 * u)
	var new_facing := act_psi + r.z + act_yaw_extra * u
	yaw_rate = angle_difference(facing, new_facing) / maxf(dt, 1e-4)
	facing = wrapf(new_facing, -PI, PI)
	if not act_contact_done and act_time >= act_clip.contact_time:
		act_contact_done = true
		if act_on_contact.is_valid():
			act_on_contact.call(self)
		action_contact.emit(self, act_clip.name)
	if act_lock_ball and not act_contact_done and has_ball():
		# keep the ball travelling into the contact point
		var cw := contact_world()
		var tleft := maxf(0.02, (act_clip.contact_time - act_time) / act_speed)
		var bv := (Vector3(cw.x, ball.position.y, cw.z) - ball.position) / tleft
		ball.vel.x = bv.x
		ball.vel.z = bv.z
	var ending := act_time >= act_end - 0.12
	var cancel := act_time >= act_cancel_after and want_speed > 0.5 and not act_down_after
	if ending or cancel:
		_end_action()


func _end_action() -> void:
	var c := act_clip
	if act_down_after and c != null:
		state = State.DOWN
		down_timer = 0.0
		vel = Vector3.ZERO
		# hold the last frame, then stand up
		_full_target = 1.0
		return
	state = State.MOVE
	_full_target = 0.0
	_full_speed = 1.0 / 0.22
	action_finished.emit(self)


func end_action_now() -> void:
	if state == State.ACTION:
		state = State.MOVE
		_full_target = 0.0
		_full_speed = 1.0 / 0.15
		action_finished.emit(self)


func _down_tick(dt: float) -> void:
	down_timer += dt
	vel = vel.move_toward(Vector3.ZERO, 8.0 * dt)
	position += vel * dt
	if down_timer > 0.5 and act_kind != "standup":
		var up := AnimLib.clip(&"gf_movement_special_idle_special_000_stand_up_from_back")
		if act_clip and act_clip.out_state == "lay_front":
			up = AnimLib.clip(&"gf_movement_special_idle_special_000_stand_up_from_front")
		if up:
			act_down_after = false
			play_action(up, {"kind": "standup", "blend": 0.2, "cancel": up.duration * 0.8})
			act_down_after = false
		else:
			state = State.MOVE
			_full_target = 0.0


## Quick helpers used by controllers -------------------------------------

func set_move(dir: Vector3, spd: float, p_sprint := false) -> void:
	dir.y = 0.0
	want_dir = dir.normalized() if dir.length() > 1e-4 else Vector3.ZERO
	want_speed = spd if want_dir != Vector3.ZERO else 0.0
	sprint = p_sprint
	want_strafe = false
	want_face = Vector3.ZERO


func set_strafe(dir: Vector3, spd: float, face: Vector3) -> void:
	dir.y = 0.0
	face.y = 0.0
	want_dir = dir.normalized() if dir.length() > 1e-4 else Vector3.ZERO
	want_speed = spd if want_dir != Vector3.ZERO else 0.0
	sprint = false
	want_strafe = true
	want_face = face.normalized() if face.length() > 1e-4 else Vector3.ZERO


func stop_move() -> void:
	want_dir = Vector3.ZERO
	want_speed = 0.0
	want_strafe = false
	sprint = false


func face_towards(p: Vector3) -> void:
	var d := p - position
	d.y = 0.0
	if d.length() > 0.01:
		want_face = d.normalized()


func teleport(p: Vector3, yaw: float) -> void:
	position = Vector3(p.x, 0.0, p.z)
	facing = yaw
	rotation = Vector3(0.0, yaw, 0.0)
	vel = Vector3.ZERO
	state = State.MOVE
	_full_target = 0.0
	_full = 0.0
	stop_move()
	reset_physics_interpolation()
