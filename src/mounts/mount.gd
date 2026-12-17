class_name Mount
extends CharacterBody3D
## A rideable horse or camel.
##
## Gaits are procedural: every leg follows its own phase of the gait cycle
## (walk / trot / canter / gallop, or the camel's pace). Planted hooves stay
## fixed in the world and swinging legs aim at a predicted landing spot, both
## solved with two-bone IK onto the ground, so the stride always matches the
## speed (no foot sliding), on slopes and while turning. The body bobs, pitches
## with the terrain and banks into turns; neck, head and tail follow the gait.
##
## Ridden, it reads the rider's intents (stick direction and strength, sprint).
## Unridden it idles and grazes, comes when called (following the street graph
## in town) and shies away from fights. Camels kneel to be mounted.

enum G { STAND, WALK, TROT, CANTER, GALLOP }
enum AI { IDLE, COME, SPOOK }

const B_ROOT := 0
const B_BODY := 1
const B_NECK := 2
const B_HEAD := 3
const B_TAIL := 4
const LEG_BONES := [[5, 6], [7, 8], [9, 10], [11, 12]]   # FL, FR, HL, HR (upper, lower)

static var all: Array[Mount] = []

# Leg phase offsets [FL, FR, HL, HR], duty factor (fraction of the cycle a hoof
# is planted), cycle length (m per cycle), body bob/pitch and head nod amounts.
const GAITS := {
	"horse": [
		{"offs": [0.25, 0.75, 0.0, 0.5], "duty": 0.62, "cyc": 1.7, "bob": 0.0, "bobf": 2.0, "pitch": 0.0, "nod": 0.0, "lift": 0.1, "roll": 0.0},
		{"offs": [0.25, 0.75, 0.0, 0.5], "duty": 0.62, "cyc": 1.7, "bob": 0.016, "bobf": 2.0, "pitch": 0.0, "nod": 0.07, "lift": 0.14, "roll": 0.01},
		{"offs": [0.0, 0.5, 0.5, 0.0], "duty": 0.42, "cyc": 2.6, "bob": 0.05, "bobf": 2.0, "pitch": 0.012, "nod": 0.025, "lift": 0.2, "roll": 0.0},
		{"offs": [0.3, 0.6, 0.0, 0.3], "duty": 0.38, "cyc": 3.6, "bob": 0.055, "bobf": 1.0, "pitch": 0.06, "nod": 0.11, "lift": 0.26, "roll": 0.0},
		{"offs": [0.45, 0.6, 0.0, 0.1], "duty": 0.3, "cyc": 6.0, "bob": 0.065, "bobf": 1.0, "pitch": 0.075, "nod": 0.15, "lift": 0.3, "roll": 0.0},
	],
	"camel": [
		{"offs": [0.0, 0.5, 0.08, 0.58], "duty": 0.6, "cyc": 2.0, "bob": 0.0, "bobf": 2.0, "pitch": 0.0, "nod": 0.0, "lift": 0.12, "roll": 0.0},
		{"offs": [0.0, 0.5, 0.08, 0.58], "duty": 0.6, "cyc": 2.0, "bob": 0.03, "bobf": 2.0, "pitch": 0.0, "nod": 0.08, "lift": 0.16, "roll": 0.035},
		{"offs": [0.0, 0.5, 0.0, 0.5], "duty": 0.45, "cyc": 3.2, "bob": 0.05, "bobf": 2.0, "pitch": 0.0, "nod": 0.06, "lift": 0.24, "roll": 0.05},
		{"offs": [0.4, 0.55, 0.0, 0.1], "duty": 0.36, "cyc": 4.2, "bob": 0.06, "bobf": 1.0, "pitch": 0.05, "nod": 0.1, "lift": 0.28, "roll": 0.0},
		{"offs": [0.4, 0.55, 0.0, 0.1], "duty": 0.32, "cyc": 5.0, "bob": 0.07, "bobf": 1.0, "pitch": 0.06, "nod": 0.12, "lift": 0.3, "roll": 0.0},
	],
}

# Handling: acceleration, braking, turn rates (rad/s), stamina, terrain factors
# and the speeds at which the gait changes up.
const HANDLING := {
	"horse": {"accel": 4.5, "brake": 8.0, "turn_slow": 2.6, "turn_fast": 1.25, "turn_still": 1.9, "stamina": 100.0, "drain": 9.0, "regen": 7.0,
		"sand": 0.72, "rock": 0.8, "field": 0.92, "gait_up": [2.6, 5.4, 10.0], "radius": 0.42, "half_len": 0.75},
	"camel": {"accel": 2.6, "brake": 6.0, "turn_slow": 1.8, "turn_fast": 0.9, "turn_still": 1.2, "stamina": 140.0, "drain": 6.0, "regen": 6.0,
		"sand": 1.0, "rock": 0.65, "field": 0.92, "gait_up": [2.6, 5.6, 8.4], "radius": 0.46, "half_len": 0.8},
}

var kind := "horse"
var variant := 0
var display_name := ""
var owner_fighter: Fighter = null      # whose animal this is (the player's own horse)
var rider: Fighter = null
var P: Dictionary                       # QuadrupedBuilder.params(kind)
var HD: Dictionary                      # HANDLING[kind]
var skeleton: Skeleton3D
var mesh_instance: MeshInstance3D
var rest: Array = []

var speed := 0.0                        # forward speed (m/s)
var yaw_rate := 0.0
var stamina := 100.0
var winded := false
var gait := G.STAND
var phase := 0.0
var freq := 0.0                         # gait cycles per second
var want_speed := 0.0                   # current request (rider or AI)
var want_yaw := 0.0
var ai := AI.IDLE
var caller: Node3D = null
var kneel := 0.0                        # camels: 0 standing .. 1 couched
var kneel_target := 0.0
var sim_lod := 0                        # 0 full, 1 reduced, 2 frozen
var external := false                   # tests drive want_speed / want_yaw directly

var _offs := [0.25, 0.75, 0.0, 0.5]
var _duty := 0.62
var _cyc := 1.7
var _bob := 0.0
var _bobf := 2.0
var _pitch_amp := 0.0
var _nod := 0.0
var _lift := 0.12
var _roll := 0.0
var _gallop_amt := 0.0
var _foot_rest: Array = []              # Vector3 (x, 0, z) under each hip, root space
var _l1: Array = []
var _l2: Array = []
var foot_p := PackedVector3Array()
var foot_lift := PackedVector3Array()
var foot_tgt := PackedVector3Array()
var foot_mode := PackedInt32Array()     # 0 planted, 1 gait swing, 2 settling step
var foot_t := PackedFloat32Array()
var _body_dy := 0.0
var _body_basis := Basis.IDENTITY
var _body_pitch := 0.0
var _slope := 0.0
var _slope_dy := 0.0
var _probe_t := 0.0
var _bank := 0.0
var _neck_pitch := 0.0
var _neck_yaw := 0.0
var _graze := 0.0
var _graze_t := 0.0
var _graze_on := false
var _look_yaw := 0.0
var _tail_t := 0.0
var _anim_acc := 0.0
var _frame := 0
var _route := PackedVector3Array()
var _ri := 0
var _stuck_t := 0.0
var _stuck_p := Vector3.ZERO
var _spook_until := 0.0
var _t := 0.0
var _rng := RandomNumberGenerator.new()
var _ray := PhysicsRayQueryParameters3D.new()
var _seated := false

func _enter_tree() -> void:
	all.append(self)

func _exit_tree() -> void:
	all.erase(self)

func setup(p_kind: String, p_variant: int, p_name := "") -> void:
	kind = p_kind
	variant = p_variant
	display_name = p_name if p_name != "" else ("Horse" if kind == "horse" else "Camel")
	P = QuadrupedBuilder.params(kind)
	HD = HANDLING[kind]
	rest = QuadrupedBuilder.rest_positions(kind)
	_rng.seed = hash(display_name) + variant * 17
	skeleton = QuadrupedBuilder.build_skeleton(kind)
	add_child(skeleton)
	mesh_instance = MeshInstance3D.new()
	mesh_instance.mesh = QuadrupedBuilder.mesh(kind, variant)
	mesh_instance.skin = QuadrupedBuilder.build_skin(kind)
	skeleton.add_child(mesh_instance)
	mesh_instance.skeleton = NodePath("..")
	mesh_instance.visibility_range_end = 260.0
	# collision: a horizontal capsule for the barrel + a vertical one that stands on the ground
	var r: float = HD.radius
	var body := CollisionShape3D.new()
	var cap := CapsuleShape3D.new()
	cap.radius = r
	cap.height = float(HD.half_len) * 2.0 + r * 2.0
	body.shape = cap
	body.rotation.x = PI * 0.5
	body.position = Vector3(0, float(P.H) + 0.02, 0)
	add_child(body)
	var legs := CollisionShape3D.new()
	var lc := CapsuleShape3D.new()
	lc.radius = r * 0.9
	lc.height = float(P.H) - 0.1
	legs.shape = lc
	legs.position = Vector3(0, lc.height * 0.5 + 0.02, 0)
	add_child(legs)
	collision_layer = 2
	collision_mask = 1 | 2
	floor_snap_length = 0.6
	floor_max_angle = deg_to_rad(42.0)
	safe_margin = 0.03
	process_physics_priority = -5
	stamina = float(HD.stamina)
	_ray.collision_mask = 1
	_ray.hit_back_faces = false
	for i in 4:
		var ui: int = LEG_BONES[i][0]
		var li: int = LEG_BONES[i][1]
		var hip: Vector3 = rest[ui]
		_foot_rest.append(Vector3(hip.x, 0.0, hip.z))
		_l1.append(((rest[li] as Vector3) - hip).length())
		_l2.append(float(P.lo_f if i < 2 else P.lo_h))
	foot_p.resize(4)
	foot_lift.resize(4)
	foot_tgt.resize(4)
	foot_mode.resize(4)
	foot_t.resize(4)

func _ready() -> void:
	want_yaw = rotation.y
	_reset_feet()

func _reset_feet() -> void:
	var xf := global_transform
	for i in 4:
		var p: Vector3 = xf * (_foot_rest[i] as Vector3)
		p.y = global_position.y
		foot_p[i] = p
		foot_mode[i] = 0

func place(pos: Vector3, yaw: float) -> void:
	global_position = pos
	rotation.y = yaw
	want_yaw = yaw
	speed = 0.0
	velocity = Vector3.ZERO
	_reset_feet()

# =============================================================================
# Rider interface
# =============================================================================
func is_free() -> bool:
	return rider == null

func set_rider(f: Fighter) -> void:
	rider = f
	_seated = false
	ai = AI.IDLE
	_graze_on = false
	if kind == "camel":
		kneel_target = 1.0

func rider_seated() -> void:
	_seated = true
	kneel_target = 0.0

func ready_for_rider() -> bool:
	## Horses take a rider at once; camels once they are couched.
	return kind != "camel" or kneel >= 0.98

func rider_leaving() -> void:
	_seated = false
	want_speed = 0.0
	if kind == "camel":
		kneel_target = 1.0

func clear_rider() -> void:
	rider = null
	_seated = false
	kneel_target = 0.0
	want_speed = 0.0

func saddle_transform() -> Transform3D:
	## World transform of the rider's root (saddle point), kept mostly upright.
	var body := Transform3D(_body_basis, (rest[B_BODY] as Vector3) + Vector3(0, _body_dy, 0))
	var seat: Vector3 = body * ((P.saddle as Vector3) - (rest[B_BODY] as Vector3))
	var wpos: Vector3 = global_transform * seat
	var b := Basis(Vector3.UP, rotation.y) * Basis(Vector3.RIGHT, _body_pitch * 0.45) * Basis(Vector3.FORWARD, _bank * 0.5)
	return Transform3D(b, wpos)

func dismount_spot(prefer_left := true) -> Vector3:
	## A free spot on the ground beside the animal (left side first).
	var space := get_world_3d().direct_space_state
	var sides := [-1.0, 1.0] if prefer_left else [1.0, -1.0]
	var w: float = float(HD.radius) + 0.75
	for s: float in sides:
		for zoff: float in [0.1, -0.6, 0.7]:
			var p: Vector3 = global_transform * Vector3(s * w, 0.0, zoff)
			var gy := _ground_y(p, global_position.y)
			var q := PhysicsShapeQueryParameters3D.new()
			var sh := CapsuleShape3D.new()
			sh.radius = 0.3
			sh.height = 1.5
			q.shape = sh
			q.transform = Transform3D(Basis.IDENTITY, Vector3(p.x, gy + 0.85, p.z))
			q.collision_mask = 1 | 2
			q.exclude = [get_rid()]
			if rider:
				q.exclude.append(rider.get_rid())
			if space.intersect_shape(q, 1).is_empty() and absf(gy - global_position.y) < 1.0:
				return Vector3(p.x, gy, p.z)
	var back: Vector3 = global_transform * Vector3(0, 0, float(HD.half_len) + 1.4)
	return Vector3(back.x, _ground_y(back, global_position.y), back.z)

# =============================================================================
# AI requests
# =============================================================================
func call_to(who: Node3D) -> void:
	caller = who
	ai = AI.COME
	_graze_on = false
	kneel_target = 0.0
	_plan_route()

func spook(from: Vector3) -> void:
	if rider:
		return
	var away := global_position - from
	away.y = 0.0
	if away.length() < 0.1:
		away = global_basis.z
	want_yaw = atan2(-away.x, -away.z)
	ai = AI.SPOOK
	_spook_until = _t + 2.5
	kneel_target = 0.0

func _plan_route() -> void:
	_route = PackedVector3Array()
	_ri = 0
	if caller == null:
		return
	var walk: WalkGraph = Game.world.get("walk") if Game.world else null
	var a := Vector2(global_position.x, global_position.z)
	var b := Vector2(caller.global_position.x, caller.global_position.z)
	if walk and a.distance_to(b) > 12.0:
		var tn := walk.nearest(b, 30.0)
		if tn >= 0:
			var ids := walk.route(a, tn)
			for id in ids:
				var q := walk.pts[id]
				_route.append(Vector3(q.x, 0.0, q.y))
	_stuck_t = 0.0
	_stuck_p = global_position

# =============================================================================
# Simulation
# =============================================================================
func _physics_process(dt: float) -> void:
	if dt <= 0.0 or skeleton == null:
		return
	_t += dt
	var player := Game.player
	var d_player := global_position.distance_to(player.global_position) if player else 0.0
	sim_lod = 0 if (rider or ai != AI.IDLE or d_player < 70.0) else (1 if d_player < 150.0 else 2)
	if sim_lod == 2:
		return
	if sim_lod == 0:
		if rider:
			_ride_control(dt)
		elif not external:
			_ai_control(dt)
		_move(dt)
		_stamina(dt)
	else:
		# far and idle: no physics (the ground may have no collision out there)
		speed = 0.0
		yaw_rate = 0.0
	# pose: every frame up close, less often further away / off screen
	_frame += 1
	_anim_acc += dt
	var every := 1
	if not rider:
		if d_player > 60.0:
			every = 4
		elif d_player > 30.0:
			every = 2
	if _frame % every == 0:
		_animate(_anim_acc)
		_anim_acc = 0.0

func _turn_rate() -> float:
	var top: float = (P.speed as Dictionary).gallop
	if absf(speed) < 0.8:
		return float(HD.turn_still)
	return lerpf(float(HD.turn_slow), float(HD.turn_fast), clampf(speed / top, 0.0, 1.0))

func _ride_control(_dt: float) -> void:
	if not _seated:
		want_speed = 0.0
		return
	var inp := rider.move_input
	var mag := inp.length()
	var sp: Dictionary = P.speed
	want_speed = 0.0
	if mag > 0.12:
		want_yaw = atan2(-inp.x, -inp.z)
		if rider.sprint and not winded:
			want_speed = sp.gallop
		elif mag > 0.78:
			want_speed = sp.canter
		elif mag > 0.45:
			want_speed = sp.trot
		else:
			want_speed = sp.walk
		# tight turns: check the pace first
		var off := absf(wrapf(want_yaw - rotation.y, -PI, PI))
		if off > deg_to_rad(110.0):
			want_speed = minf(want_speed, float(sp.walk))
		elif off > deg_to_rad(60.0):
			want_speed = minf(want_speed, float(sp.trot))
	else:
		want_yaw = rotation.y

func _ai_control(dt: float) -> void:
	var sp: Dictionary = P.speed
	match ai:
		AI.IDLE:
			want_speed = 0.0
			want_yaw = rotation.y
			_graze_t -= dt
			if _graze_t <= 0.0:
				_graze_on = not _graze_on and kneel < 0.1
				_graze_t = _rng.randf_range(5.0, 11.0) if _graze_on else _rng.randf_range(4.0, 9.0)
				if not _graze_on:
					_look_yaw = _rng.randf_range(-0.5, 0.5)
		AI.SPOOK:
			want_speed = sp.trot
			if _t > _spook_until:
				ai = AI.IDLE
		AI.COME:
			if caller == null or not is_instance_valid(caller):
				ai = AI.IDLE
				return
			var cp := caller.global_position
			var to := cp - global_position
			to.y = 0.0
			var d := to.length()
			var tgt := cp
			# follow the street route while far, head straight in the open or when close
			while _ri < _route.size() and d > 14.0:
				var q := _route[_ri]
				var dq := Vector2(q.x - global_position.x, q.z - global_position.z).length()
				if dq < (3.5 if speed > 5.0 else 2.2):
					_ri += 1
				else:
					tgt = q
					break
			var tv := tgt - global_position
			tv.y = 0.0
			if d < 3.2:
				want_speed = 0.0
				want_yaw = atan2(-to.x, -to.z)
				if speed < 0.2 and absf(wrapf(want_yaw - rotation.y, -PI, PI)) < 0.3:
					ai = AI.IDLE
					_graze_t = 6.0
					_graze_on = false
				return
			want_yaw = atan2(-tv.x, -tv.z)
			if d > 40.0:
				want_speed = sp.gallop if not winded else sp.canter
			elif d > 16.0:
				want_speed = sp.canter
			elif d > 7.0:
				want_speed = sp.trot
			else:
				want_speed = sp.walk
			var off := absf(wrapf(want_yaw - rotation.y, -PI, PI))
			if off > deg_to_rad(80.0):
				want_speed = minf(want_speed, float(sp.walk))
			# stuck: skip a route point, then re-plan
			_stuck_t += dt
			if _stuck_t > 1.6:
				if global_position.distance_to(_stuck_p) < 0.6:
					if _ri < _route.size():
						_ri += 1
					else:
						_plan_route()
				_stuck_t = 0.0
				_stuck_p = global_position

func _terrain_factor() -> float:
	var f := 1.0
	var c := Terrain.ground_class(global_position.x, global_position.z) if Game.world else 0
	if c == 64:
		f = float(HD.sand)
	elif c == 255:
		f = float(HD.rock)
	elif c == 192:
		f = float(HD.field)
	# climbing slows, very steep slopes stop
	f *= clampf(1.0 - maxf(_slope, 0.0) * 1.3, 0.4, 1.0)
	return f

func _move(dt: float) -> void:
	var top := want_speed * _terrain_factor()
	if kneel > 0.02 or kneel_target > 0.5:
		top = 0.0
	var acc: float = HD.accel if top > speed else HD.brake
	speed = move_toward(speed, top, acc * dt)
	# turning
	var diff := wrapf(want_yaw - rotation.y, -PI, PI)
	var rate := _turn_rate()
	if kneel > 0.02:
		rate = 0.0
	var step := clampf(diff, -rate * dt, rate * dt)
	rotation.y += step
	yaw_rate = lerpf(yaw_rate, step / dt, 1.0 - exp(-10.0 * dt))
	# water: animals wade into shallows but stop before deep water
	var fwd := -global_basis.z
	if speed > 0.1 and Game.world:
		var ahead := global_position + fwd * (float(HD.half_len) + 1.0 + speed * 0.25)
		if _deep_water(ahead):
			speed = move_toward(speed, 0.0, 30.0 * dt)
	var hv := fwd * speed
	velocity.x = hv.x
	velocity.z = hv.z
	if is_on_floor():
		velocity.y = -0.8
	else:
		velocity.y -= 22.0 * dt
	var before := global_position
	move_and_slide()
	# blocked by a wall: let the gait follow the real speed
	var moved := Vector2(global_position.x - before.x, global_position.z - before.z).length() / dt
	if moved < speed - 0.5:
		speed = lerpf(speed, moved, 0.5)
	# safety net: never fall through the ground
	var gy := Terrain.height(global_position.x, global_position.z) if Game.world else -INF
	if global_position.y < gy - 1.5:
		global_position.y = gy + 0.2
		velocity.y = 0.0

func _deep_water(p: Vector3) -> bool:
	var walk: WalkGraph = Game.world.get("walk") if Game.world else null
	if walk:
		return walk.in_water(Vector2(p.x, p.z)) and Terrain.height(p.x, p.z) < global_position.y - 0.9
	return Terrain.height(p.x, p.z) < WorldDef.SEA - 0.8

func _stamina(dt: float) -> void:
	var mx: float = HD.stamina
	if gait == G.GALLOP and rider:
		stamina = maxf(stamina - float(HD.drain) * dt, 0.0)
		if stamina <= 0.0:
			winded = true
	else:
		var r: float = HD.regen * (1.6 if gait <= G.WALK else 1.0)
		stamina = minf(stamina + r * dt, mx)
	if winded and stamina > mx * 0.35:
		winded = false

# =============================================================================
# Procedural animation
# =============================================================================
func _ground_y(p: Vector3, ref_y: float) -> float:
	if sim_lod == 0:
		_ray.from = Vector3(p.x, ref_y + 1.3, p.z)
		_ray.to = Vector3(p.x, ref_y - 2.5, p.z)
		var hit := get_world_3d().direct_space_state.intersect_ray(_ray)
		if not hit.is_empty():
			return (hit.position as Vector3).y
	var walk: WalkGraph = Game.world.get("walk") if Game.world else null
	if walk:
		return walk.height_at(Vector2(p.x, p.z))
	return Terrain.height(p.x, p.z) if Game.world else ref_y

func _pick_gait(dt: float) -> void:
	var up: Array = HD.gait_up
	var g := gait
	var s := speed
	var moving := s > 0.12
	if not moving:
		g = G.STAND
	else:
		var want := G.WALK
		if s > float(up[2]):
			want = G.GALLOP
		elif s > float(up[1]):
			want = G.CANTER
		elif s > float(up[0]):
			want = G.TROT
		# hysteresis: only drop a gait well below its threshold
		if want < gait and gait > G.WALK and s > float(up[gait - 2]) - 0.35:
			want = gait
		g = want
	gait = g
	var gd: Dictionary = GAITS[kind][gait]
	var k := 1.0 - exp(-4.0 * dt)
	for i in 4:
		var target: float = (gd.offs as Array)[i]
		var cur: float = _offs[i]
		_offs[i] = fposmod(cur + wrapf(target - cur, -0.5, 0.5) * k, 1.0)
	_duty = lerpf(_duty, float(gd.duty), k)
	_cyc = lerpf(_cyc, float(gd.cyc), k)
	_bob = lerpf(_bob, float(gd.bob), k)
	_bobf = float(gd.bobf)
	_pitch_amp = lerpf(_pitch_amp, float(gd.pitch), k)
	_nod = lerpf(_nod, float(gd.nod), k)
	_lift = lerpf(_lift, float(gd.lift), k)
	_roll = lerpf(_roll, float(gd.roll), k)
	_gallop_amt = lerpf(_gallop_amt, 1.0 if gait >= G.CANTER else 0.0, k)

func _animate(dt: float) -> void:
	if dt <= 0.0:
		return
	_pick_gait(dt)
	var xf := global_transform
	var turning := absf(yaw_rate) > 0.3 and speed < 0.5
	var moving := (speed > 0.12 or turning) and kneel < 0.02
	freq = speed / maxf(_cyc, 0.1)
	if turning and freq < 0.9:
		freq = 0.9
	if moving:
		phase = fposmod(phase + freq * dt, 1.0)
	var stance_len := (speed / maxf(freq, 0.05)) * _duty if moving else 0.0
	var vel_h := Vector3(velocity.x, 0.0, velocity.z)
	# --- feet ---------------------------------------------------------------
	var worst := -1
	var worst_d := 0.16
	var any_step := false
	for i in 4:
		var hl: Vector3 = _foot_rest[i]
		if moving:
			var lp := fposmod(phase + float(_offs[i]), 1.0)
			if lp >= _duty:
				var w := (lp - _duty) / maxf(1.0 - _duty, 0.01)
				if foot_mode[i] != 1:
					foot_mode[i] = 1
					foot_lift[i] = foot_p[i]
				var tt := (1.0 - w) * (1.0 - _duty) / maxf(freq, 0.05)
				var fy := rotation.y + yaw_rate * tt
				var fpos := global_position + vel_h * tt
				var land := fpos + Basis(Vector3.UP, fy) * (hl + Vector3(0, 0, -stance_len * 0.5))
				land.y = _ground_y(land, global_position.y)
				var s := w * w * (3.0 - 2.0 * w)
				var p := foot_lift[i].lerp(land, s)
				p.y += _lift * sin(PI * w) * (1.1 if i < 2 else 0.9)
				foot_p[i] = p
			else:
				if foot_mode[i] != 0:
					foot_mode[i] = 0
				# keep planted hooves within reach of where the gait wants them
				var s2 := lp / maxf(_duty, 0.01)
				var ideal: Vector3 = xf * (hl + Vector3(0, 0, -stance_len * 0.5 + stance_len * s2))
				var dv := foot_p[i] - ideal
				dv.y = 0.0
				var dl := dv.length()
				if dl > 0.32:
					var fp := foot_p[i] - dv / dl * (dl - 0.32)
					fp.y = _ground_y(fp, global_position.y)
					foot_p[i] = fp
		else:
			var ideal2: Vector3 = xf * hl
			if foot_mode[i] == 1:
				foot_mode[i] = 2
				foot_t[i] = 0.0
				foot_lift[i] = foot_p[i]
				var tg := ideal2
				tg.y = _ground_y(ideal2, global_position.y)
				foot_tgt[i] = tg
			if foot_mode[i] == 2:
				any_step = true
				foot_t[i] = minf(foot_t[i] + dt / 0.3, 1.0)
				var w2 := foot_t[i]
				var s3 := w2 * w2 * (3.0 - 2.0 * w2)
				var p2 := foot_lift[i].lerp(foot_tgt[i], s3)
				p2.y += 0.1 * sin(PI * w2)
				foot_p[i] = p2
				if w2 >= 1.0:
					foot_mode[i] = 0
			else:
				var dv2 := foot_p[i] - ideal2
				dv2.y = 0.0
				if dv2.length() > worst_d:
					worst_d = dv2.length()
					worst = i
	if not moving and not any_step and worst >= 0 and kneel < 0.02:
		foot_mode[worst] = 2
		foot_t[worst] = 0.0
		foot_lift[worst] = foot_p[worst]
		var ideal3: Vector3 = xf * (_foot_rest[worst] as Vector3)
		ideal3.y = _ground_y(ideal3, global_position.y)
		foot_tgt[worst] = ideal3
	# --- body ---------------------------------------------------------------
	var H: float = P.H
	var hz: float = P.hz
	_probe_t -= dt
	if _probe_t <= 0.0:
		_probe_t = 0.08
		var fw := -xf.basis.z
		var gf := _ground_y(global_position + fw * hz, global_position.y)
		var gb := _ground_y(global_position - fw * hz, global_position.y)
		_slope = clampf(atan2(gf - gb, 2.0 * hz), -0.5, 0.5)
		_slope_dy = clampf((gf + gb) * 0.5 - global_position.y, -0.4, 0.4)
	var kneel_k := kneel * kneel * (3.0 - 2.0 * kneel)
	var front_k := clampf(kneel_k * 2.0, 0.0, 1.0)
	var hind_k := clampf(kneel_k * 2.0 - 1.0, 0.0, 1.0)
	var drop := H - 0.62
	var fd := front_k * drop
	var hd := hind_k * drop
	var ph := TAU * phase
	var bob := -_bob * (0.5 + 0.5 * cos(_bobf * ph)) if moving else 0.0
	var breathe := 0.006 * sin(_t * 1.7)
	_body_dy = _slope_dy + bob + breathe - 0.06 - (fd + hd) * 0.5
	var pitch_osc := _pitch_amp * sin(ph) if moving else 0.0
	_body_pitch = _slope + pitch_osc + atan2(hd - fd, 2.0 * hz)
	_bank = lerpf(_bank, clampf(-yaw_rate * speed * 0.03, -0.2, 0.2), 1.0 - exp(-6.0 * dt))
	var roll := _bank + (_roll * sin(ph) if moving else 0.0)
	_body_basis = Basis(Vector3.RIGHT, _body_pitch) * Basis(Vector3.FORWARD, roll)
	var body_pos: Vector3 = (rest[B_BODY] as Vector3) + Vector3(0, _body_dy, 0)
	skeleton.set_bone_pose_position(B_BODY, body_pos)
	skeleton.set_bone_pose_rotation(B_BODY, _body_basis.get_rotation_quaternion())
	var body_g := Transform3D(_body_basis, body_pos)
	# --- legs (two-bone IK in skeleton space) -------------------------------
	var inv := skeleton.global_transform.affine_inverse()
	for i in 4:
		var ui: int = LEG_BONES[i][0]
		var li: int = LEG_BONES[i][1]
		var front := i < 2
		var hip: Vector3 = body_g * ((rest[ui] as Vector3) - (rest[B_BODY] as Vector3))
		var target: Vector3 = inv * foot_p[i]
		var lk := front_k if front else hind_k
		if lk > 0.0:
			# couched: the lower leg folds under the body
			var fold: Vector3 = (_foot_rest[i] as Vector3) + Vector3(0, 0.05, 0.12 if front else -0.12)
			target = target.lerp(fold, lk)
		var pole := _body_basis * (Vector3(0, 0, -1) if front else Vector3(0, 0, 1))
		var res := HumanoidRig.solve_two_bone(hip, target, float(_l1[i]), float(_l2[i]), pole, _body_basis)
		skeleton.set_bone_pose_rotation(ui, (res[0] as Basis).get_rotation_quaternion())
		skeleton.set_bone_pose_rotation(li, (res[1] as Basis).get_rotation_quaternion())
	# --- neck, head, tail ---------------------------------------------------
	var graze_want := 1.0 if (_graze_on and not rider and not moving and kneel < 0.05) else 0.0
	_graze = move_toward(_graze, graze_want, dt * 0.8)
	var gz := _graze * _graze * (3.0 - 2.0 * _graze)
	var nod := (_nod * sin(_bobf * ph + 0.6) if moving else 0.012 * sin(_t * 0.9))
	var stretch := -0.22 * _gallop_amt
	var neck_pitch := nod + stretch - gz * 1.25 - _body_pitch * 0.5 + 0.18 * front_k
	_neck_pitch = lerpf(_neck_pitch, neck_pitch, 1.0 - exp(-12.0 * dt))
	var look := clampf(yaw_rate * 0.3, -0.4, 0.4) + (_look_yaw * (1.0 - gz) if not moving else 0.0)
	_neck_yaw = lerpf(_neck_yaw, look, 1.0 - exp(-3.0 * dt))
	skeleton.set_bone_pose_rotation(B_NECK, (Basis(Vector3.UP, _neck_yaw) * Basis(Vector3.RIGHT, _neck_pitch)).get_rotation_quaternion())
	var head_pitch := -_neck_pitch * 0.4 - gz * 0.7 + (0.05 * sin(_t * 6.0) * gz)
	skeleton.set_bone_pose_rotation(B_HEAD, Quaternion(Vector3.RIGHT, head_pitch))
	_tail_t += dt * (1.0 + speed * 0.4)
	var swish := sin(_tail_t * 1.4) * 0.12 + (sin(_tail_t * 7.0) * 0.25 if fmod(_t, 9.0) < 1.2 else 0.0)
	var lift := -0.9 * _gallop_amt - 0.15 * clampf(speed / 4.0, 0.0, 1.0)
	skeleton.set_bone_pose_rotation(B_TAIL, (Basis(Vector3.RIGHT, lift) * Basis(Vector3.FORWARD, swish)).get_rotation_quaternion())
	# kneeling animation (camels)
	kneel = move_toward(kneel, kneel_target, dt / 1.3)
