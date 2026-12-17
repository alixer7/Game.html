class_name Civilian
extends Node3D
## A townsperson. Kinematic (no physics body): walks the WalkGraph to the goal of
## its current routine step, then performs it (talk, sit, work, play, rest in the
## mosque courtyard, go home). Reacts to danger by fleeing or cowering and to the
## player by stepping aside or chatting. Driven and pooled by CrowdManager.

enum A { WALK, IDLE, TALK, SIT, WORK, PLAY, FLEE, COWER, ENTER, CHAT, STUMBLE }

const WALK_ANIMS := {"citizen_f": "walk_f", "elder": "walk_elder"}

var crowd: CrowdManager
var visual: CharacterVisual
var anim: AnimationPlayer
var look: Dictionary
var role := "citizen_m"
var active := false
var state := A.IDLE
var state_t := 0.0
var dur := 0.0
var path := PackedVector2Array()
var path_w := PackedFloat32Array()
var path_i := 0
var side := 0.0
var walk_speed := 1.3
var run_speed := 3.8
var goal := {}
var pos2 := Vector2.ZERO
var vel2 := Vector2.ZERO
var yaw := 0.0
var _y := 0.0
var _cur_anim := ""
var _anim_acc := 0.0
var _frame := 0
var dist_to_player := 0.0
var danger := Vector2.ZERO
var play_center := Vector2.ZERO
var _resume_state := A.IDLE
var _resume_dur := 0.0
var _push := Vector2.ZERO
var keeper := {}               # shop / stall POI this person tends (shopkeeper)
var _keep_t := 0.0
var _call_t := 0.0

func setup(c: CrowdManager, p_role: String, seed_value: int) -> void:
	crowd = c
	role = p_role
	look = CharacterLooks.make(role, seed_value)
	if WALK_ANIMS.has(role) and not (role == "citizen_f" and look.get("archetype", "") != "woman"):
		look["walk_anim"] = WALK_ANIMS[role]
	if role == "elder":
		look["idle_anim"] = "cane" if look.get("cane", false) else "hands_behind"
	visual = CharacterVisual.new()
	visual.name = "Visual"
	add_child(visual)
	visual.setup(look, 1, false)
	anim = visual.player
	anim.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	var arch: String = look.get("archetype", "average")
	var ls := visual.leg_scale
	walk_speed = (0.85 if role == "elder" or arch == "elder" else (1.15 if role == "child" else 1.3)) * clampf(ls, 0.65, 1.1) * randf_range(0.9, 1.1)
	run_speed = (2.4 if role == "elder" else 4.0) * clampf(ls, 0.65, 1.1)
	deactivate()

func activate(p: Vector2, facing: float) -> void:
	active = true
	visible = true
	pos2 = p
	yaw = facing
	keeper = {}
	_y = crowd.graph.height_at(p)
	position = Vector3(p.x, _y, p.y)
	rotation.y = yaw
	vel2 = Vector2.ZERO
	side = randf_range(-0.75, 0.75)
	_cur_anim = ""
	_frame = randi() % 8
	set_process(false)

func deactivate() -> void:
	active = false
	visible = false
	path = PackedVector2Array()
	goal = {}
	state = A.IDLE

# -----------------------------------------------------------------------------
func play_anim(n: String, blend := 0.25, spd := 1.0) -> void:
	if _cur_anim == n:
		anim.speed_scale = spd
		return
	_cur_anim = n
	anim.play(n, blend)
	anim.speed_scale = spd

func _set_route(ids: PackedInt64Array) -> void:
	path = PackedVector2Array()
	path_w = PackedFloat32Array()
	var g := crowd.graph
	for id in ids:
		path.append(g.pts[id])
		path_w.append(g.half_w[id])
	path_i = 0

func go(target_node: int, g: Dictionary) -> bool:
	_set_route(crowd.graph.route(pos2, target_node))
	if path.is_empty():
		return false
	goal = g
	if g.has("p"):
		path.append(g.p)
		path_w.append(0.0)
	state = A.WALK
	state_t = 0.0
	return true

func start_activity() -> void:
	var act: String = goal.get("act", "idle")
	state_t = 0.0
	dur = float(goal.get("dur", randf_range(8.0, 25.0)))
	vel2 = Vector2.ZERO
	if goal.has("yaw"):
		yaw = float(goal.yaw)
	match act:
		"sit":
			state = A.SIT
			play_anim("sit", 0.4)
		"work":
			state = A.WORK
			play_anim("work" if role != "merchant" or randf() < 0.5 else "talk", 0.4)
		"talk":
			state = A.TALK
			play_anim("talk", 0.4, randf_range(0.85, 1.1))
		"play":
			state = A.PLAY
			play_center = pos2
		"pray":
			state = A.IDLE
			play_anim("idle", 0.4)
		"enter":
			state = A.ENTER
		_:
			state = A.IDLE
			play_anim(look.get("idle_anim", "idle"), 0.4)

func alarm(src: Vector2, close: bool) -> void:
	if state == A.FLEE or state == A.COWER:
		danger = src
		return
	danger = src
	if close and (role == "child" or role == "elder" or randf() < 0.25):
		state = A.COWER
		state_t = 0.0
		dur = randf_range(2.5, 4.5)
		vel2 = Vector2.ZERO
		play_anim("cower", 0.15)
		return
	_flee()

func _flee() -> void:
	var away := (pos2 - danger).normalized()
	if away == Vector2.ZERO:
		away = Vector2.RIGHT.rotated(randf() * TAU)
	var n := crowd.graph.random_node_near(pos2 + away * 32.0, 0.0, 14.0, crowd.rng)
	state = A.FLEE
	state_t = 0.0
	dur = randf_range(7.0, 11.0)
	if n >= 0:
		_set_route(crowd.graph.route(pos2, n))
	else:
		path = PackedVector2Array()
		path_i = 0
	goal = {}

func chat(with_pos: Vector2, line: String) -> void:
	## The player talks to this person.
	_resume_state = state if state != A.WALK else A.IDLE
	_resume_dur = dur
	state = A.CHAT
	state_t = 0.0
	dur = 4.0
	vel2 = Vector2.ZERO
	yaw = atan2(-(with_pos.x - pos2.x), -(with_pos.y - pos2.y))
	play_anim("talk" if randf() < 0.7 else "wave", 0.2)
	if Game.hud and Game.hud.has_method("bubble"):
		Game.hud.bubble(self, line, 4.0)

func stumble(from: Vector2) -> void:
	if state == A.STUMBLE or state == A.FLEE or state == A.COWER:
		return
	_resume_state = A.WALK if state == A.WALK else state
	state = A.STUMBLE
	state_t = 0.0
	dur = 0.6
	vel2 = (pos2 - from).normalized() * 1.2
	play_anim("hit_b", 0.08)

func can_chat() -> bool:
	return active and state != A.FLEE and state != A.COWER and state != A.ENTER and state != A.STUMBLE

# -----------------------------------------------------------------------------
func tick(dt: float) -> void:
	state_t += dt
	match state:
		A.WALK, A.FLEE, A.ENTER:
			_follow_path(dt)
		A.PLAY:
			_play(dt)
		A.COWER:
			if state_t > dur:
				_flee()
		A.CHAT:
			if state_t > dur:
				state = _resume_state
				dur = _resume_dur
				state_t = 0.0
				_cur_anim = ""
				if state == A.IDLE or state == A.TALK or state == A.SIT or state == A.WORK:
					start_activity()
		A.STUMBLE:
			pos2 += vel2 * dt
			vel2 = vel2.move_toward(Vector2.ZERO, dt * 3.0)
			if state_t > dur:
				state = _resume_state
				_cur_anim = ""
				if state == A.WALK and path.is_empty():
					state = A.IDLE
		A.WORK when not keeper.is_empty():
			_tend_shop(dt)
		_:
			if state_t > dur:
				crowd.next_activity(self)
	# separation / player avoidance
	if _push != Vector2.ZERO and state != A.SIT:
		pos2 += _push * dt
	_push = Vector2.ZERO
	# height (bridges, slopes), smoothed
	var gy := crowd.graph.height_at(pos2)
	_y = lerpf(_y, gy, minf(1.0, dt * 10.0))
	position = Vector3(pos2.x, _y, pos2.y)
	rotation.y = lerp_angle(rotation.y, yaw, minf(1.0, dt * 8.0))

func _follow_path(dt: float) -> void:
	if path_i >= path.size():
		if state == A.FLEE:
			if state_t > dur:
				crowd.next_activity(self)
			else:
				_flee()
			return
		if state == A.ENTER or goal.get("act", "") == "enter":
			crowd.release(self)
			return
		start_activity()
		return
	var tgt := path[path_i]
	var last := path_i == path.size() - 1
	# lateral offset keeps people spread across the street (not on the last point)
	if not last and path_i > 0:
		var dir := (path[path_i] - path[path_i - 1]).normalized()
		tgt += Vector2(-dir.y, dir.x) * side * clampf(path_w[path_i] - 1.2, 0.0, 2.2)
	var to := tgt - pos2
	var d := to.length()
	var spd := run_speed if state == A.FLEE else walk_speed
	if crowd.rain and state != A.FLEE:
		spd *= 1.35
	if d < (0.6 if not last else 0.25):
		path_i += 1
		return
	var want := to / d * spd
	vel2 = vel2.lerp(want, minf(1.0, dt * 6.0))
	pos2 += vel2 * dt
	if vel2.length() > 0.1:
		yaw = atan2(-vel2.x, -vel2.y)
	var sp := vel2.length()
	if state == A.FLEE:
		play_anim("run", 0.2, clampf(sp / (4.6 * visual.leg_scale), 0.6, 1.4))
	elif sp / visual.leg_scale > 2.0:
		play_anim("jog", 0.2, clampf(sp / (3.0 * visual.leg_scale), 0.6, 1.4))
	else:
		var wa: String = look.get("walk_anim", "walk")
		var ref := 0.85 if wa == "walk_elder" else (1.2 if wa == "walk_f" else 1.35)
		play_anim(wa, 0.25, clampf(sp / (ref * visual.leg_scale), 0.5, 1.6))
	if state_t > 90.0 and state != A.FLEE:
		crowd.next_activity(self)    # stuck safety

func _play(dt: float) -> void:
	# children chase each other around a fountain or square
	var a := state_t * 0.9 + float(get_instance_id() % 7)
	var tgt := play_center + Vector2(cos(a), sin(a * 1.3)) * 3.5
	var to := tgt - pos2
	vel2 = vel2.lerp(to.limit_length(1.0) * 3.0, minf(1.0, dt * 3.0))
	pos2 += vel2 * dt
	if vel2.length() > 0.2:
		yaw = atan2(-vel2.x, -vel2.y)
	play_anim("jog", 0.25, clampf(vel2.length() / (3.0 * visual.leg_scale), 0.5, 1.3))
	if state_t > dur:
		crowd.next_activity(self)

func _tend_shop(dt: float) -> void:
	## Shopkeepers alternate between arranging goods, chatting and calling out to passers-by.
	_keep_t -= dt
	_call_t -= dt
	if _keep_t <= 0.0:
		_keep_t = randf_range(5.0, 12.0)
		var opts := ["idle", "talk", "work", "idle"]
		play_anim(opts[randi() % opts.size()], 0.4, randf_range(0.85, 1.1))
	if _call_t <= 0.0 and dist_to_player < 5.0 and dist_to_player > 1.5:
		_call_t = randf_range(14.0, 30.0)
		play_anim("wave", 0.25)
		_keep_t = 1.6
		if Game.hud and Game.hud.has_method("bubble"):
			Game.hud.bubble(self, crowd.LINES.merchant[randi() % crowd.LINES.merchant.size()], 3.0)

func animate(dt: float) -> void:
	anim.advance(dt)
