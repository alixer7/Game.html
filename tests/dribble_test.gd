extends SceneTree
## Close control and body physics on a cleared pitch, driven through the human
## input interface:
##  - movement: 10 m / 30 m sprint times from standing, braking distance from a
##    sprint, time for a 90-degree cut at speed (no ball)
##  - dribbling: sprint, stop, cuts, turns, a zig-zag and slow close control; the
##    ball must stay his (never further than a step or two away) in every case
## usage: godot --headless --path . -s res://tests/dribble_test.gd

var m: Match
var src: Src
var problems: Array = []
var parked := {}


class Src:
	var stick := Vector2.ZERO
	var events: Array = []
	var held := {}
	func get_stick() -> Vector2:
		return stick
	func consume_events() -> Array:
		var e := events
		events = []
		return e
	func is_held(b: String) -> bool:
		return bool(held.get(b, false))


func _initialize() -> void:
	seed(11)
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 1, "half_minutes": 30.0, "human_team": 0, "quality": 0})
	m.set_physics_process(false)
	src = Src.new()
	m.human.source = src
	m.human.auto_switch = false
	m.start_match()
	m._set_phase(Match.Phase.PLAYING)
	_movement()
	_dribbling()
	if problems.is_empty():
		print("DRIBBLE OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _step(n := 1) -> void:
	for i in n:
		m._physics_process(1.0 / 60.0)
		for p in parked:
			p.teleport(parked[p], 0.0)


func _clear_pitch(keep: Array) -> void:
	var i := 0
	parked.clear()
	for p in m.players:
		if p in keep:
			continue
		var x := -50.0 + float(i % 22) * 4.5
		parked[p] = Vector3(x, 0.0, 39.5 if p.team == 0 else -39.5)
		p.teleport(parked[p], 0.0)
		i += 1


func _stick(dir: Vector3, mag := 1.0) -> void:
	# no camera: world +x = stick right, world -z = stick up
	src.stick = Vector2(dir.x, dir.z).normalized() * mag


func _player() -> Footballer:
	return m.teams[0].players[7]


func _carrier(pos: Vector3, yaw: float, with_ball := true) -> Footballer:
	var p := _player()
	_clear_pitch([p])
	p.teleport(pos, yaw)
	m.human.switch_to(p, true)
	if with_ball:
		m.ball.place(pos + p.forward() * 0.45)
		m.actions.claim(p, p.forward())
		m.ball.vel = Vector3.ZERO
		m.ball.spin = Vector3.ZERO
	else:
		m.ball.place(Vector3(0, Ball.RADIUS, 30))
	m.phase = Match.Phase.PLAYING
	src.held.clear()
	src.stick = Vector2.ZERO
	return p


# ---------------------------------------------------------------- body

func _movement() -> void:
	var p := _carrier(Vector3(-40, 0, 0), PI * 0.5, false)
	src.held["R"] = true
	_stick(Vector3(1, 0, 0))
	var t := 0.0
	var t10 := -1.0
	var t30 := -1.0
	while t < 8.0 and t30 < 0.0:
		_step()
		t += 1.0 / 60.0
		var d := p.position.x + 40.0
		if t10 < 0.0 and d >= 10.0:
			t10 = t
		if d >= 30.0:
			t30 = t
	var top := p.speed()
	print("sprint from standing: 10 m in %.2f s, 30 m in %.2f s, %.1f m/s (%.0f km/h)" % [t10, t30, top, top * 3.6])
	if t10 < 1.55 or t10 > 2.3:
		problems.append("10 m sprint time %.2f s (real footballers ~1.7-2.0 s)" % t10)
	if t30 < 3.6 or t30 > 4.9:
		problems.append("30 m sprint time %.2f s (real ~4.0-4.5 s)" % t30)
	# braking from full sprint
	src.stick = Vector2.ZERO
	src.held["R"] = false
	var x0 := p.position.x
	t = 0.0
	while p.speed() > 0.2 and t < 4.0:
		_step()
		t += 1.0 / 60.0
	print("stop from %.1f m/s: %.1f m in %.2f s" % [top, p.position.x - x0, t])
	if p.position.x - x0 < 2.0 or p.position.x - x0 > 6.0:
		problems.append("braking distance %.1f m" % (p.position.x - x0))
	# 90 degree cut at full speed
	p = _carrier(Vector3(-40, 0, 0), PI * 0.5, false)
	src.held["R"] = true
	_stick(Vector3(1, 0, 0))
	_step(240)
	var v0 := p.speed()
	_stick(Vector3(0, 0, 1))
	t = 0.0
	var min_v := v0
	var heading := 0.0
	while t < 3.0:
		_step()
		t += 1.0 / 60.0
		min_v = minf(min_v, p.speed())
		heading = rad_to_deg(Vector3(1, 0, 0).angle_to(Vector3(p.vel.x, 0, p.vel.z)))
		if heading > 80.0 and p.speed() > 3.0:
			break
	print("90 deg cut at %.1f m/s: new heading after %.2f s, slowest %.1f m/s" % [v0, t, min_v])
	if t < 0.35 or t > 1.6:
		problems.append("90 deg cut takes %.2f s" % t)
	src.held.clear()


# ---------------------------------------------------------------- ball

## runs the stick program [[time, dir or null, sprint, mag]] and checks control
func _drill(name: String, start_yaw: float, program: Array, duration: float, max_gap := 2.6) -> void:
	var p := _carrier(Vector3(-30, 0, 0), start_yaw)
	var t := 0.0
	var worst := 0.0
	var touches := [0]
	var cb := func(kind, data):
		if kind == "touch" and data.get("player") == p:
			touches[0] += 1
	m.match_event.connect(cb)
	var lost_at := -1.0
	var idx := 0
	var start := p.position
	while t < duration:
		while idx < program.size() and t >= float(program[idx][0]):
			var e: Array = program[idx]
			if e[1] == null:
				src.stick = Vector2.ZERO
			else:
				_stick(e[1], float(e[3]) if e.size() > 3 else 1.0)
			src.held["R"] = bool(e[2])
			idx += 1
		_step()
		t += 1.0 / 60.0
		var gap := Vector2(m.ball.position.x - p.position.x, m.ball.position.z - p.position.z).length()
		worst = maxf(worst, gap)
		if m.ball.owner_player != p and lost_at < 0.0:
			lost_at = t
	m.match_event.disconnect(cb)
	var gap_end := Vector2(m.ball.position.x - p.position.x, m.ball.position.z - p.position.z).length()
	print("%-26s %4.1f m run, %2d touches, ball at most %.2f m away, ends %.2f m away%s" % [name + ":", p.position.distance_to(start), touches[0], worst, gap_end,
		"" if lost_at < 0.0 else "  LOST at %.2f s" % lost_at])
	if lost_at >= 0.0:
		problems.append("%s: lost the ball after %.2f s" % [name, lost_at])
	if worst > max_gap:
		problems.append("%s: ball got %.2f m away" % [name, worst])
	src.held.clear()
	src.stick = Vector2.ZERO


func _dribbling() -> void:
	var E := Vector3(1, 0, 0)
	var N := Vector3(0, 0, -1)
	var S := Vector3(0, 0, 1)
	var W := Vector3(-1, 0, 0)
	_drill("jog", PI * 0.5, [[0.0, E, false]], 5.0, 1.6)
	_drill("sprint", PI * 0.5, [[0.0, E, true]], 5.0)
	_drill("sprint then stop", PI * 0.5, [[0.0, E, true], [3.0, null, false]], 5.5)
	_drill("sprint, 90 deg cut", PI * 0.5, [[0.0, E, true], [3.0, S, true]], 5.5)
	_drill("jog, 90 deg cut", PI * 0.5, [[0.0, E, false], [2.5, N, false]], 4.5, 1.8)
	_drill("jog, turn back", PI * 0.5, [[0.0, E, false], [2.5, W, false]], 5.0, 1.8)
	_drill("sprint, turn back", PI * 0.5, [[0.0, E, true], [3.0, W, true]], 6.0)
	var zig := []
	for i in 10:
		var a := 0.9 if i % 2 == 0 else -0.9
		zig.append([0.6 * i, Vector3(cos(a), 0, sin(a)), false])
	_drill("zig-zag", PI * 0.5, zig, 6.0, 1.8)
	var circle := []
	for i in 24:
		var a := TAU * float(i) / 24.0
		circle.append([0.25 * i, Vector3(cos(a), 0, sin(a)), false, 0.45])
	_drill("slow circle (close)", PI * 0.5, circle, 6.0, 1.2)
	_drill("stand still", PI * 0.5, [[0.0, null, false]], 3.0, 1.0)
