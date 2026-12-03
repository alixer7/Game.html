class_name AnimLib
extends RefCounted
## Shared animation library + per-clip metadata (ball contact time / position, ball
## direction, entry speed, root-motion curve) and clip selection helpers.
##
## Clip metadata coordinates are in the character's model space at the clip start:
## x = character's left, y = up, z = forward. Root curves hold [t, x, z, yaw] samples.

const META_PATH := "res://assets/characters/anim_meta.json"
const ANIMS_PATH := "res://assets/characters/football_anims.glb"

static var _library: AnimationLibrary
static var _meta: Dictionary = {}
static var _clips: Dictionary = {}     # name -> Clip
static var _by_type: Dictionary = {}   # type -> Array[Clip]


class Clip:
	var name: StringName
	var type: String
	var duration := 0.0
	var contact_time := -1.0
	var contact_pos := Vector3.ZERO
	var ball_dir := Vector3.ZERO
	var ball_dir_angle := 0.0      # radians, + = to the character's left
	var speed_in := 0.0
	var speed_out := 0.0
	var root_end := Vector3.ZERO
	var yaw_end := 0.0
	var curve := PackedFloat32Array()   # t, x, z, yaw interleaved
	var mirrored := false
	var foot := "right"
	var tags := ""
	var power := 1.0
	var out_state := ""
	var speed := 0.0               # loops
	var stride := 0.0
	var move_dir := Vector3.ZERO

	func has_contact() -> bool:
		return contact_time >= 0.0

	## root offset (x, z) and yaw at time t (clamped to the clip)
	func root_at(t: float) -> Vector3:
		var n := curve.size() / 4
		if n == 0:
			return Vector3.ZERO
		if t <= curve[0]:
			return Vector3(curve[1], curve[2], curve[3])
		var last := (n - 1) * 4
		if t >= curve[last]:
			return Vector3(curve[last + 1], curve[last + 2], curve[last + 3])
		# binary search
		var lo := 0
		var hi := n - 1
		while hi - lo > 1:
			var mid := (lo + hi) >> 1
			if curve[mid * 4] <= t:
				lo = mid
			else:
				hi = mid
		var i0 := lo * 4
		var i1 := hi * 4
		var u := (t - curve[i0]) / maxf(1e-6, curve[i1] - curve[i0])
		return Vector3(lerpf(curve[i0 + 1], curve[i1 + 1], u), lerpf(curve[i0 + 2], curve[i1 + 2], u), lerpf(curve[i0 + 3], curve[i1 + 3], u))

	## root velocity (local x, z) at time t
	func root_vel_at(t: float) -> Vector2:
		var a := root_at(maxf(0.0, t - 0.03))
		var b := root_at(minf(duration, t + 0.03))
		var dt := minf(duration, t + 0.03) - maxf(0.0, t - 0.03)
		if dt <= 1e-4:
			return Vector2.ZERO
		return Vector2(b.x - a.x, b.y - a.y) / dt


static func ensure_loaded() -> void:
	if _library != null:
		return
	var txt := FileAccess.get_file_as_string(META_PATH)
	_meta = JSON.parse_string(txt)
	var ps: PackedScene = load(ANIMS_PATH)
	var inst := ps.instantiate()
	var ap: AnimationPlayer = inst.find_child("AnimationPlayer", true, false)
	_library = ap.get_animation_library(&"")
	inst.free()
	# loops: set loop mode on the shared animations
	for n in _meta:
		var m: Dictionary = _meta[n]
		var c := Clip.new()
		c.name = StringName(n)
		c.type = m.get("type", "")
		c.duration = m.get("duration", 0.0)
		if m.has("contact_time"):
			c.contact_time = m["contact_time"]
			var cp: Array = m["contact_pos"]
			c.contact_pos = Vector3(cp[0], cp[1], cp[2])
		if m.has("balldirection"):
			var bd: Array = m["balldirection"]
			c.ball_dir = Vector3(bd[0], bd[1], bd[2]).normalized()
			c.ball_dir_angle = atan2(c.ball_dir.x, c.ball_dir.z)
		c.speed_in = m.get("speed_in", 0.0)
		c.speed_out = m.get("speed_out", 0.0)
		if m.has("root_end"):
			var re: Array = m["root_end"]
			c.root_end = Vector3(re[0], re[1], re[2])
		c.yaw_end = m.get("root_yaw_end", 0.0)
		if m.has("root_curve"):
			var arr := PackedFloat32Array()
			for s in m["root_curve"]:
				arr.append(s[0])
				arr.append(s[1])
				arr.append(s[2])
				arr.append(s[3])
			c.curve = arr
		c.mirrored = m.get("mirrored", false)
		c.foot = m.get("foot", "right")
		c.tags = n
		c.power = float(m.get("touch_maxpowerfactor", "1.0"))
		c.out_state = m.get("outgoing_special_state", "")
		c.speed = m.get("speed", 0.0)
		c.stride = m.get("stride", 0.0)
		if m.has("move_dir"):
			var md: Array = m["move_dir"]
			c.move_dir = Vector3(md[0], md[1], md[2])
		_clips[c.name] = c
		if not _by_type.has(c.type):
			_by_type[c.type] = []
		_by_type[c.type].append(c)
		var anim := _library.get_animation(c.name)
		if anim:
			if m.get("mode", "") == "loop" or c.type == "loop" or n.begins_with("rb_idle"):
				anim.loop_mode = Animation.LOOP_LINEAR
			else:
				anim.loop_mode = Animation.LOOP_NONE


static func library() -> AnimationLibrary:
	ensure_loaded()
	return _library


static func clip(n: StringName) -> Clip:
	ensure_loaded()
	return _clips.get(n)


static func has_clip(n: StringName) -> bool:
	ensure_loaded()
	return _clips.has(n)


static func clips_of(type: String) -> Array:
	ensure_loaded()
	return _by_type.get(type, [])


## Generic action clip chooser.
##  type        clip type (shortpass, highpass, shot, trap, sliding, interfere, deflect, ...)
##  speed       current ground speed
##  dir_local   desired ball / action direction in the player's local frame (x left, z fwd)
##  ball_local  ball position in the local frame now (Vector3.INF = ignore)
##  opts        include / exclude substrings, max contact time, ball height, ball_vel
##              (local ball velocity, used to predict the ball at each clip's contact time)
static func pick(type: String, speed: float, dir_local: Vector3, ball_local: Vector3, opts := {}) -> Clip:
	ensure_loaded()
	var best: Clip = null
	var best_cost := INF
	var include: Array = opts.get("include", [])
	var exclude: Array = opts.get("exclude", ["lastditch", "header", "throw", "bicycle", "zidane", "headerdive"])
	var max_ct: float = opts.get("max_contact", 0.6)
	var height: float = opts.get("height", 0.11)
	var height_tol: float = opts.get("height_tol", 0.35)
	var w_dir: float = opts.get("w_dir", 2.2)
	var w_speed: float = opts.get("w_speed", 0.45)
	var w_time: float = opts.get("w_time", 2.0)
	var w_pos: float = opts.get("w_pos", 1.4)
	var dir_angle := atan2(dir_local.x, dir_local.z)
	var ball_vel: Vector3 = opts.get("ball_vel", Vector3.ZERO)
	var types: Array = [type] if type != "" else []
	if opts.has("types"):
		types = opts["types"]
	for t in types:
		for c: Clip in _by_type.get(t, []):
			if not c.has_contact():
				continue
			if c.contact_time > max_ct:
				continue
			var nm := String(c.name)
			var skip := false
			for e in exclude:
				if nm.find(e) >= 0:
					skip = true
					break
			if skip:
				continue
			if include.size() > 0:
				var ok := false
				for inc in include:
					if nm.find(inc) >= 0:
						ok = true
						break
				if not ok:
					continue
			if absf(c.contact_pos.y - height) > height_tol:
				continue
			var cost := 0.0
			if c.ball_dir != Vector3.ZERO and dir_local != Vector3.ZERO:
				var da := absf(angle_difference(c.ball_dir_angle, dir_angle))
				# the clip can be rotated by up to ~35 degrees for free
				cost += w_dir * maxf(0.0, da - 0.6) + 0.25 * da
			cost += w_speed * absf(c.speed_in - speed)
			cost += w_time * maxf(0.0, c.contact_time - 0.14)
			if ball_local != Vector3.INF:
				# warp needed: where the clip expects the ball vs where it will be at contact
				var exp_ball := Vector2(c.contact_pos.x, c.contact_pos.z)
				var bp := ball_local + ball_vel * c.contact_time
				cost += w_pos * exp_ball.distance_to(Vector2(bp.x, bp.z))
			cost += randf() * 0.05
			if cost < best_cost:
				best_cost = cost
				best = c
	return best
