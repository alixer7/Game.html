extends SceneTree
## Deterministic checks of the human controls on a cleared pitch:
##  - a pass aimed with the stick reaches the intended team-mate (several angles,
##    short and long, tap and hold)
##  - shots aimed at the goal from different spots end up on target
##  - the stick moves the player in any direction (360 degrees, analog speed)
## usage: godot --headless --path . -s res://tests/controls_test.gd

var m: Match
var src: Src
var problems: Array = []
var results: Array = []
var parked := {}   # player -> parking spot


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
	seed(5)
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 1, "half_minutes": 30.0, "human_team": 0, "quality": 0})
	m.set_physics_process(false)
	src = Src.new()
	m.human.source = src
	m.start_match()
	m._set_phase(Match.Phase.PLAYING)
	_run()
	for r in results:
		print(r)
	if problems.is_empty():
		print("CONTROLS OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _step(n: int) -> void:
	for i in n:
		m._physics_process(1.0 / 60.0)
		for p in parked:
			p.teleport(parked[p], 0.0)


## park everybody far away, then place the actors
func _clear_pitch(keep: Array) -> void:
	var i := 0
	parked.clear()
	for p in m.players:
		if p in keep or p.keeper:
			continue
		# own team behind the play, opponents deep in their half (keeps receivers onside)
		var x := -50.0 + float(i % 11) * 1.5 if p.team == 0 else 38.0 + float(i % 11) * 1.2
		var z := 39.5 if p.team == 0 else -39.5
		parked[p] = Vector3(x, 0.0, z)
		p.teleport(parked[p], 0.0)
		i += 1


func _stick_for(dir: Vector3) -> Vector2:
	# no camera: world +x = stick right, world -z = stick up
	return Vector2(dir.x, dir.z).normalized()


func _setup_carrier(pos: Vector3, yaw: float) -> Footballer:
	var t: Team = m.teams[0]
	var p: Footballer = t.players[7]
	p.teleport(pos, yaw)
	m.ball.place(pos + p.forward() * 0.45 + Vector3(0, Ball.RADIUS, 0))
	m.actions.claim(p, p.forward())
	m.human.switch_to(p, true)
	m.ball.vel = Vector3.ZERO
	return p


func _press(btn: String, hold: float) -> void:
	src.held[btn] = true
	src.events.append([btn, true])
	_step(maxi(1, int(hold * 60.0)))
	src.held[btn] = false
	src.events.append([btn, false])


func _run() -> void:
	var t: Team = m.teams[0]
	# ---- passing: receiver at various angles / distances
	var cases := [[Vector3(14, 0, 0), 0.15], [Vector3(10, 0, 9), 0.1], [Vector3(-8, 0, 12), 0.15], [Vector3(0, 0, -18), 0.45], [Vector3(26, 0, -10), 0.6], [Vector3(-20, 0, 0), 0.5]]
	var ok_passes := 0
	for c in cases:
		var rel: Vector3 = c[0]
		var hold: float = c[1]
		var carrier := _setup_carrier(Vector3(-10, 0, 0), PI * 0.5)
		var recv: Footballer = t.players[9]
		recv.teleport(carrier.position + rel, atan2(-rel.x, -rel.z))
		recv.stop_move()
		_clear_pitch([carrier, recv])
		m.phase = Match.Phase.PLAYING
		src.stick = _stick_for(rel)
		_step(2)
		_press("A", hold)
		src.stick = Vector2.ZERO
		var got := false
		for k in 240:
			_step(1)
			if OS.get_cmdline_user_args().has("debug") and k % 20 == 0:
				var pr = m.pass_receiver(0)
				print("  t=%d ball=%s v=%.1f recv=%s v=%.1f state=%d human=%s pass_recv=%s kicked=%s" % [k, str(m.ball.position), m.ball.vel.length(), str(recv.position), recv.speed(), recv.state, m.human.player.display_name, pr.display_name if pr != null else "-", str(m.ball.last_touch.display_name if m.ball.last_touch else "-")])
			if m.ball.owner_player == recv:
				got = true
				break
		results.append("pass to %s (hold %.2fs): %s" % [str(rel), hold, "received" if got else "FAILED (owner=%s ball=%s)" % [str(m.ball.owner_player.display_name if m.ball.owner_player else null), str(m.ball.position)]])
		if got:
			ok_passes += 1
	if ok_passes < cases.size() - 1:
		problems.append("only %d/%d aimed passes reached the team-mate" % [ok_passes, cases.size()])
	# ---- shooting from different positions (goal at +x for team 0)
	var spots := [Vector3(36, 0, 0), Vector3(38, 0, -10), Vector3(40, 0, 12), Vector3(30, 0, 4)]
	var on_target := 0
	for sp: Vector3 in spots:
		var carrier2 := _setup_carrier(sp, PI * 0.5)
		_clear_pitch([carrier2])
		m.phase = Match.Phase.PLAYING
		var gk: Footballer = m.teams[1].keeper()
		gk.set_physics_process(false)
		gk.teleport(Vector3(52.0, 0, 0), -PI * 0.5)
		var aim: Vector3 = Vector3(52.5, 0, -2.0 if sp.z >= 0 else 2.0) - sp
		src.stick = _stick_for(aim)
		_step(2)
		var shots0: int = m.stats[0]["on_target"]
		_press("B", 0.45)
		src.stick = Vector2.ZERO
		_step(90)
		var good: bool = m.stats[0]["on_target"] > shots0
		results.append("shot from %s: %s" % [str(sp), "on target" if good else "off target (ball %s)" % str(m.ball.position)])
		if good:
			on_target += 1
		m._set_phase(Match.Phase.PLAYING)
		m.goal_info = {}
	if on_target < spots.size() - 1:
		problems.append("only %d/%d aimed shots on target" % [on_target, spots.size()])
	# ---- 360-degree analog movement
	m.human.auto_switch = false
	var mover := _setup_carrier(Vector3(0, 0, 0), 0.0)
	mover.release_ball()
	m.ball.place(Vector3(40, Ball.RADIUS, 30))
	_clear_pitch([mover])
	var worst := 0.0
	for k in 12:
		var ang := TAU * float(k) / 12.0 + 0.13
		var dir := Vector3(cos(ang), 0, sin(ang))
		src.stick = _stick_for(dir)
		_step(45)
		var v := Vector3(mover.vel.x, 0, mover.vel.z)
		var err := rad_to_deg(v.normalized().angle_to(dir)) if v.length() > 0.5 else 180.0
		worst = maxf(worst, err)
	results.append("360 movement: worst heading error after 0.75 s = %.1f deg" % worst)
	if worst > 6.0:
		problems.append("player does not follow the stick direction precisely (%.1f deg)" % worst)
	# analog speed: half stick = jog, full = run
	src.stick = Vector2(0.35, 0)
	_step(90)
	var slow := mover.speed()
	src.stick = Vector2(1.0, 0)
	_step(90)
	var fast := mover.speed()
	results.append("analog speed: stick 0.35 -> %.1f m/s, stick 1.0 -> %.1f m/s" % [slow, fast])
	if not (slow < fast * 0.75):
		problems.append("analog stick magnitude does not change the speed")
