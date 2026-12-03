class_name CameraRig
extends Camera3D
## Broadcast match camera. It sits high in the main stand (the +Z side of the
## pitch), dollies along the touchline and pans to follow the play with critically
## damped smoothing, leads into the space the attack is heading for and keeps the
## framing constant by zooming with distance. Penalties get a camera behind the
## taker, goals a closer shot of the scorer.

enum Mode { BROADCAST, TELE, CLOSE }

const PRESETS := {
	Mode.BROADCAST: {"height": 14.0, "back": 22.0, "fov": 29.0, "dolly": 0.88},
	Mode.TELE: {"height": 19.0, "back": 32.0, "fov": 28.0, "dolly": 0.82},
	Mode.CLOSE: {"height": 10.5, "back": 15.0, "fov": 33.0, "dolly": 0.93},
}

var m: Match
var mode := Mode.BROADCAST
var focus := Vector3.ZERO
var _focus_v := Vector3.ZERO
var _pos := Vector3.ZERO
var _pos_v := Vector3.ZERO
var _fov := 31.0
var _fov_v := 0.0
var _special := ""          # "", "penalty", "goal"
var _special_blend := 0.0
var _initialized := false


func setup(p_match: Match, p_mode: int = Mode.BROADCAST) -> void:
	m = p_match
	mode = p_mode as Mode
	# moved every rendered frame from _process: never interpolate it
	physics_interpolation_mode = Node.PHYSICS_INTERPOLATION_MODE_OFF
	near = 0.25
	far = 600.0
	current = true
	snap()


## jump straight to the framing for the current state (after fades / restarts)
func snap() -> void:
	focus = _target_focus()
	_focus_v = Vector3.ZERO
	var pr: Dictionary = PRESETS[mode]
	_pos = _desired_pos(focus, pr)
	_pos_v = Vector3.ZERO
	_fov = _desired_fov(pr)
	_fov_v = 0.0
	_apply()
	_initialized = true


func _process(delta: float) -> void:
	if m == null:
		return
	if not _initialized:
		snap()
	var dt := minf(delta, 0.05)
	_update_special(dt)
	var pr: Dictionary = PRESETS[mode]
	var tgt := _target_focus()
	# a bit stiffer when the ball moves fast so it never leaves the frame
	var stiff := 3.2 + clampf(m.ball.vel.length() / 25.0, 0.0, 1.0) * 2.5
	focus = _spring(focus, tgt, _focus_v, stiff, dt)
	_focus_v = _spring_v
	var want := _desired_pos(focus, pr)
	_pos = _spring(_pos, want, _pos_v, 2.6, dt)
	_pos_v = _spring_v
	_fov = _spring_f(_fov, _desired_fov(pr), dt)
	_apply()


var _spring_v := Vector3.ZERO


## critically damped spring step; the new velocity is left in _spring_v
func _spring(x: Vector3, target: Vector3, v: Vector3, omega: float, dt: float) -> Vector3:
	var f := 1.0 + 2.0 * dt * omega
	var oo := omega * omega
	var hoo := dt * oo
	var hhoo := dt * hoo
	var det_inv := 1.0 / (f + hhoo)
	var det_x := f * x + dt * v + hhoo * target
	var det_v := v + hoo * (target - x)
	_spring_v = det_v * det_inv
	return det_x * det_inv


func _spring_f(x: float, target: float, dt: float) -> float:
	var omega := 2.0
	var f := 1.0 + 2.0 * dt * omega
	var oo := omega * omega
	var det_inv := 1.0 / (f + dt * dt * oo)
	var nx := (f * x + dt * _fov_v + dt * dt * oo * target) * det_inv
	_fov_v = (_fov_v + dt * oo * (target - x)) * det_inv
	return nx


func _target_focus() -> Vector3:
	var ball: Ball = m.ball
	var b := ball.position
	var t := Vector3(b.x, 0.0, b.z)
	var o = ball.owner_player
	if o != null and not ball.held:
		# lead into the direction of play
		t += Vector3(o.vel.x, 0.0, o.vel.z) * 0.45
		var team: Team = m.teams[o.team]
		t.x += team.attack_dir * 3.0
	else:
		t += Vector3(ball.vel.x, 0.0, ball.vel.z) * 0.22
	# keep the controlled player in the picture as well
	var cp = m.controlled_player()
	if cp != null and is_instance_valid(cp) and m.phase == Match.Phase.PLAYING:
		var c: Vector3 = cp.position
		var d := Vector2(c.x - t.x, c.z - t.z).length()
		if d < 30.0:
			t = t.lerp(Vector3(c.x, 0.0, c.z), 0.18)
	if m.phase == Match.Phase.GOAL and not m.goal_info.is_empty():
		var sc = m.goal_info.get("scorer")
		if sc != null and is_instance_valid(sc):
			t = sc.position
	t.x = clampf(t.x, -Pitch.HALF_LENGTH + 4.0, Pitch.HALF_LENGTH - 4.0)
	t.z = clampf(t.z, -Pitch.HALF_WIDTH + 2.0, Pitch.HALF_WIDTH - 1.0)
	return t


func _desired_pos(f: Vector3, pr: Dictionary) -> Vector3:
	var p := Vector3(f.x * float(pr["dolly"]), float(pr["height"]), Pitch.HALF_WIDTH + float(pr["back"]))
	# move in a little when play is on the far side, keeping the size on screen
	p.z -= (Pitch.HALF_WIDTH - f.z) * 0.18
	p.x = clampf(p.x, -40.0, 40.0)
	if _special_blend > 0.0:
		p = p.lerp(_special_pos(), _special_blend)
	return p


func _desired_fov(pr: Dictionary) -> float:
	var base := float(pr["fov"])
	var ref := float(pr["back"]) + Pitch.HALF_WIDTH * 0.5
	var d := Vector2(_pos.x - focus.x, _pos.z - focus.z).length()
	var fv := base * clampf(ref / maxf(d, 1.0), 0.78, 1.12)
	if _special_blend > 0.0:
		fv = lerpf(fv, 34.0 if _special == "penalty" else 30.0, _special_blend)
	return fv


func _update_special(dt: float) -> void:
	var want := ""
	if m.phase == Match.Phase.SET_PIECE and m.set_piece.kind == "penalty":
		want = "penalty"
	elif m.phase == Match.Phase.GOAL and m.phase_time > 0.8:
		want = "goal"
	if want != "":
		_special = want
		_special_blend = minf(1.0, _special_blend + dt * 1.6)
	else:
		_special_blend = maxf(0.0, _special_blend - dt * 1.6)
		if _special_blend == 0.0:
			_special = ""


func _special_pos() -> Vector3:
	match _special:
		"penalty":
			var spot: Vector3 = m.set_piece.spot
			var side := signf(spot.x)
			return spot + Vector3(-side * 11.0, 3.2, 1.5)
		"goal":
			var f := focus
			return Vector3(f.x * 0.9, 7.0, f.z + 16.0)
	return _pos


func _apply() -> void:
	var look := focus + Vector3(0.0, 0.6, 0.0)
	if _special == "penalty" and _special_blend > 0.0:
		var gx := signf(m.set_piece.spot.x) * Pitch.HALF_LENGTH
		look = look.lerp(Vector3(gx, 1.4, 0.0), _special_blend)
	var tr := Transform3D(Basis.IDENTITY, _pos)
	if (look - _pos).length() > 0.1:
		tr = tr.looking_at(look, Vector3.UP)
	global_transform = tr
	fov = _fov
