class_name CameraRig
extends Node3D
## Third-person orbit camera: smoothed follow, collision (sphere cast against the
## world), lock-on framing, gentle auto-recentre while running, trauma-based
## shake, FOV kick. Touch/mouse/gamepad all feed add_look_input().

var follow: Node3D
var cam: Camera3D
var yaw := 0.0
var pitch := deg_to_rad(-12.0)
var distance := 4.4
var height := 1.5
var lock_target: Node3D
var base_fov := 62.0
var _pos := Vector3.ZERO
var _dist_cur := 4.4
var _trauma := 0.0
var _shake_t := 0.0
var _idle_look := 0.0
var _noise := FastNoiseLite.new()
var _fov_kick := 0.0
var _shape := SphereShape3D.new()
var _query := PhysicsShapeQueryParameters3D.new()
var _excluded: Array[RID] = []
var _side := 0.0
var _shift := Vector3.ZERO
var lock_angle := 30.0
var _combat := false
var _ride := 0.0

func _ready() -> void:
	top_level = true
	cam = Camera3D.new()
	cam.fov = base_fov
	cam.near = 0.08
	cam.far = 1500.0
	add_child(cam)
	cam.current = true
	_noise.frequency = 0.9
	_shape.radius = 0.22
	_query.shape = _shape
	_query.collision_mask = 1
	Events.request_screen_shake.connect(shake)
	Game.camera_rig = self

func set_follow(n: Node3D) -> void:
	follow = n
	if n is CollisionObject3D:
		_excluded = [(n as CollisionObject3D).get_rid()]
	_pos = n.global_position + Vector3(0, height, 0)
	yaw = n.global_rotation.y

func add_look_input(rel: Vector2) -> void:
	## rel in radians (already scaled by sensitivity).
	yaw -= rel.x
	var inv := -1.0 if Settings.get_value("camera_invert_y", false) else 1.0
	pitch = clampf(pitch - rel.y * inv, deg_to_rad(-62.0), deg_to_rad(38.0))
	_idle_look = 0.0

func shake(strength: float, _duration := 0.2) -> void:
	_trauma = clampf(_trauma + strength, 0.0, 1.0)

func forward_flat() -> Vector3:
	return Vector3(-sin(yaw), 0, -cos(yaw))

func right_flat() -> Vector3:
	return Vector3(cos(yaw), 0, -sin(yaw))

func _unhandled_input(e: InputEvent) -> void:
	if e is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		var s := 0.0024 * float(Settings.get_value("camera_sensitivity", 1.0))
		add_look_input((e as InputEventMouseMotion).relative * s)

func _process(dt: float) -> void:
	if follow == null or not is_instance_valid(follow):
		return
	# gamepad right stick
	var rs := Input.get_vector("cam_left", "cam_right", "cam_up", "cam_down")
	if rs.length() > 0.05:
		add_look_input(rs * dt * 2.6 * float(Settings.get_value("camera_sensitivity", 1.0)))
	_idle_look += dt
	# riding: a higher, wider view (the follow point is the saddle)
	var riding := follow is Fighter and (follow as Fighter).mount != null
	_ride = move_toward(_ride, 1.0 if riding else 0.0, dt * 1.5)
	var fpos := follow.global_position + Vector3(0, lerpf(height, 0.95, _ride), 0)
	# horizontal follow tight, vertical softer (stairs, jumps)
	var kh := 1.0 - exp(-14.0 * dt)
	var kv := 1.0 - exp(-7.0 * dt)
	_pos.x = lerpf(_pos.x, fpos.x, kh)
	_pos.z = lerpf(_pos.z, fpos.z, kh)
	_pos.y = lerpf(_pos.y, fpos.y, kv)
	_combat = follow is Fighter and (follow as Fighter).visual != null and (follow as Fighter).visual.weapon_drawn
	var vel := Vector3.ZERO
	if follow is CharacterBody3D:
		vel = (follow as CharacterBody3D).velocity
	var spd := Vector2(vel.x, vel.z).length()
	# lock-on framing: the camera orbits a point between player and target and
	# sits off the player's left shoulder, so the opponent's sword arm faces it
	var shift := Vector3.ZERO
	if lock_target and is_instance_valid(lock_target):
		var to_t := lock_target.global_position - follow.global_position
		to_t.y = 0.0
		if to_t.length() > 0.3:
			shift = to_t * 0.38
			var want_yaw := atan2(-to_t.x, -to_t.z) - deg_to_rad(lock_angle)
			yaw = lerp_angle(yaw, want_yaw, 1.0 - exp(-4.5 * dt))
			var want_pitch := deg_to_rad(-17.0)
			pitch = lerpf(pitch, want_pitch, 1.0 - exp(-3.0 * dt))
	elif _idle_look > 1.2 and spd > 2.5:
		# auto recentre behind the movement direction when the player is not steering the camera
		var want_yaw := atan2(-vel.x, -vel.z)
		var diff := absf(wrapf(want_yaw - yaw, -PI, PI))
		if diff < deg_to_rad(120.0):
			yaw = lerp_angle(yaw, want_yaw, (1.0 - exp(-0.9 * dt)) * clampf(spd / 6.0, 0.0, 1.0))
	var want_dist := distance * float(Settings.get_value("camera_distance", 1.0))
	if lock_target and is_instance_valid(lock_target):
		want_dist *= 1.08
	want_dist *= 1.0 + clampf((spd - 4.5) / 6.0, 0.0, 0.18)
	want_dist *= lerpf(1.0, 1.45, _ride)
	var basis_cam := Basis.from_euler(Vector3(pitch, yaw, 0.0))
	_shift = _shift.lerp(shift, 1.0 - exp(-5.0 * dt))
	var pivot := _pos + _shift
	_side = lerpf(_side, 0.0 if lock_target else (0.3 if _combat else 0.0), 1.0 - exp(-3.0 * dt))
	var side := basis_cam.x * _side
	var desired := pivot + side + basis_cam.z * want_dist
	# collision: sphere-cast from the pivot
	var hit_frac := _cast(pivot, desired)
	var target_dist := want_dist * hit_frac
	if target_dist < _dist_cur:
		_dist_cur = target_dist
	else:
		_dist_cur = lerpf(_dist_cur, target_dist, 1.0 - exp(-4.0 * dt))
	var cpos := pivot + (side + basis_cam.z * want_dist).normalized() * _dist_cur
	global_position = cpos
	global_basis = basis_cam
	# shake
	_trauma = maxf(_trauma - dt * 1.6, 0.0)
	_shake_t += dt
	var sh := _trauma * _trauma
	cam.position = Vector3(_noise.get_noise_2d(_shake_t * 60.0, 0.0), _noise.get_noise_2d(0.0, _shake_t * 60.0), 0.0) * sh * 0.14
	cam.rotation.z = _noise.get_noise_2d(_shake_t * 40.0, 50.0) * sh * 0.05
	# FOV kick when sprinting
	_fov_kick = lerpf(_fov_kick, clampf((spd - 4.6) * (2.4 if _ride < 0.5 else 0.9), 0.0, 9.0), 1.0 - exp(-3.0 * dt))
	cam.fov = base_fov + _fov_kick

func _cast(from: Vector3, to: Vector3) -> float:
	var space := get_world_3d().direct_space_state
	if space == null:
		return 1.0
	_query.transform = Transform3D(Basis.IDENTITY, from)
	_query.motion = to - from
	_query.exclude = _excluded
	var r := space.cast_motion(_query)
	if r.size() < 2:
		return 1.0
	return clampf(r[0], 0.08, 1.0)
