extends SceneTree
## Manual passing on a cleared pitch, through the human input interface:
##  - the ball goes where the stick aims; the game nudges it at most PASS_ASSIST
##    (10%) of the way to the team-mate aimed at
##  - an accurate pass of the right weight reaches a standing team-mate's feet:
##    he hardly has to move to take it
##  - control switches to the receiver as the ball leaves the passer's foot
##  - the gauge decides the weight: under-hit passes arrive slowly, over-hit fast
## usage: godot --headless --path . -s res://tests/pass_test.gd

var m: Match
var src: Src
var problems: Array = []
var parked := {}
var kick_tick := -1
var ticks := 0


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
	seed(9)
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 1, "half_minutes": 30.0, "human_team": 0, "quality": 0})
	m.set_physics_process(false)
	src = Src.new()
	m.human.source = src
	m.human.auto_switch = false
	m.start_match()
	m._set_phase(Match.Phase.PLAYING)
	m.match_event.connect(func(kind, data):
		if kind == "kick" and data.get("player") != null and data["player"].team == 0:
			kick_tick = ticks)
	_run()
	if problems.is_empty():
		print("PASSING OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _step(n := 1) -> void:
	for i in n:
		ticks += 1
		m._physics_process(1.0 / 60.0)
		for p in parked:
			p.teleport(parked[p], 0.0)


func _clear_pitch(keep: Array) -> void:
	var i := 0
	parked.clear()
	for p in m.players:
		if p in keep:
			continue
		parked[p] = Vector3(-50.0 + float(i % 22) * 4.5, 0.0, 39.5 if p.team == 0 else -39.5)
		p.teleport(parked[p], 0.0)
		i += 1


func _stick_for(dir: Vector3) -> Vector2:
	return Vector2(dir.x, dir.z).normalized()


## one pass: receiver at `rel` from the passer, stick rotated `aim_off` degrees
## from him, gauge held for the distance `gauge_d`. Returns a result dictionary.
func _pass(rel: Vector3, aim_off: float, gauge_d: float) -> Dictionary:
	var t: Team = m.teams[0]
	var carrier: Footballer = t.players[7]
	var recv: Footballer = t.players[9]
	carrier.teleport(Vector3(-10, 0, 0), PI * 0.5)
	recv.teleport(carrier.position + rel, atan2(-rel.x, -rel.z))
	recv.stop_move()
	_clear_pitch([carrier, recv])
	m.ball.place(carrier.position + carrier.forward() * 0.45)
	m.actions.claim(carrier, carrier.forward())
	m.ball.vel = Vector3.ZERO
	m.human.switch_to(carrier, true)
	m.phase = Match.Phase.PLAYING
	var aim := rel.normalized().rotated(Vector3.UP, deg_to_rad(aim_off))
	src.stick = _stick_for(aim)
	_step(3)
	var pw := HumanController.power_for_distance("pass", gauge_d)
	src.held["A"] = true
	src.events.append(["A", true])
	_step(maxi(1, int(round(pw * HumanController.CHARGE_TIME * 60.0))))
	src.held["A"] = false
	src.events.append(["A", false])
	kick_tick = -1
	var res := {"received": false, "switch_ok": false}
	var recv_start := recv.position
	for k in 300:
		_step()
		if kick_tick == ticks and not res.has("dir"):
			var bv := Vector3(m.ball.vel.x, 0, m.ball.vel.z)
			var to_r := Vector3(recv.position.x - m.ball.position.x, 0, recv.position.z - m.ball.position.z)
			res["dir"] = bv
			res["off_recv"] = rad_to_deg(bv.signed_angle_to(to_r, Vector3.UP))
			res["off_stick"] = rad_to_deg(aim.signed_angle_to(bv, Vector3.UP))
			res["stick_to_recv"] = rad_to_deg(aim.signed_angle_to(to_r, Vector3.UP))
			res["switch_ok"] = m.human.player == recv
			res["speed"] = bv.length()
			res["miss"] = to_r.length() * sin(deg_to_rad(absf(res["off_recv"])))
			res["recv_speed"] = recv.speed()
			recv_start = recv.position
			src.stick = Vector2.ZERO
		if m.ball.owner_player == recv:
			res["received"] = true
			res["arrive"] = res.get("last_ball_speed", 0.0)
			break
		if m.ball.owner_player == null:
			res["last_ball_speed"] = m.ball.ground_speed()
	res["recv_moved"] = recv.position.distance_to(recv_start)
	src.stick = Vector2.ZERO
	return res


func _run() -> void:
	# accurate passes of the right weight to a standing team-mate
	for c in [[Vector3(15, 0, 0), "15 m"], [Vector3(14, 0, 14), "20 m diagonal"], [Vector3(-6, 0, -24), "25 m back-across"], [Vector3(34, 0, 6), "35 m"]]:
		var rel: Vector3 = c[0]
		var r := _pass(rel, 0.0, rel.length())
		print("accurate %-17s: received=%s, switch at contact=%s, receiver moved %.2f m, ball %.1f m/s off by %.1f deg, arrived at %.1f m/s" % [
			c[1], str(r["received"]), str(r["switch_ok"]), r["recv_moved"], r.get("speed", 0.0), r.get("off_recv", 0.0), r.get("arrive", 0.0)])
		if not r["received"]:
			problems.append("accurate pass (%s) not received" % c[1])
		if not r["switch_ok"]:
			problems.append("control did not switch to the receiver at the kick (%s)" % c[1])
		# he steps across by the pass's (skill) error and settles his momentum; no more
		var allowed: float = 1.2 + 1.3 * float(r.get("miss", 0.0)) + 0.4 * float(r.get("recv_speed", 0.0))
		if r["recv_moved"] > allowed:
			problems.append("receiver had to run %.1f m for an accurate pass (%s, allowed %.1f)" % [r["recv_moved"], c[1], allowed])
	# the stick decides: aim 25 degrees wide -> the ball goes (almost) there
	var assist_n := 0
	var assist_sum := 0.0
	for side in [-1.0, 1.0]:
		for i in 3:
			var r2 := _pass(Vector3(20, 0, 0), 25.0 * side, 20.0)
			var frac: float = 1.0 - absf(r2["off_recv"]) / absf(r2["stick_to_recv"])
			assist_sum += frac
			assist_n += 1
			print("aimed %+.0f deg wide: ball %.1f deg from the stick, %.1f deg from the receiver (assist %.0f%%)" % [25.0 * side, r2["off_stick"], r2["off_recv"], frac * 100.0])
	var assist := assist_sum / assist_n
	print("mean assist towards the receiver: %.1f%% (allowed: 10%%)" % (assist * 100.0))
	if assist > 0.14 or assist < 0.0:
		problems.append("pass assist %.0f%% (should be about 10%%)" % (assist * 100.0))
	# slightly off target (5 deg at 20 m): he steps across and takes it
	var r3 := _pass(Vector3(20, 0, 0), 5.0, 20.0)
	print("5 deg off at 20 m: received=%s, receiver moved %.2f m" % [str(r3["received"]), r3["recv_moved"]])
	if not r3["received"]:
		problems.append("slightly misplaced pass not collected")
	# weight: the gauge decides how hard it is hit
	var soft := _pass(Vector3(24, 0, 0), 0.0, 12.0)
	var hard := _pass(Vector3(24, 0, 0), 0.0, 40.0)
	print("24 m pass under-hit: %.1f m/s off the foot, received=%s (receiver came %.1f m); over-hit: %.1f m/s, received=%s" % [
		soft["speed"], str(soft["received"]), soft["recv_moved"], hard["speed"], str(hard["received"])])
	if not (hard["speed"] > soft["speed"] * 1.4):
		problems.append("the gauge hardly changes the pass weight (%.1f vs %.1f m/s)" % [soft["speed"], hard["speed"]])
