extends SceneTree
## Goalkeeper and the hand-ball law: inside his penalty area he catches / parries
## with his hands; outside it (sweeping, a long ball, a shot from range while he
## is off his line) he may only use his feet and body; with the ball in his
## hands he cannot walk out of the area; a deliberate back pass is not caught.
## usage: godot --headless --path . -s res://tests/keeper_test.gd

var m: Match
var src: Src
var problems: Array = []
var parked := {}
var violations := 0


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
	seed(7)
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 1, "half_minutes": 30.0, "human_team": 0, "quality": 0})
	m.set_physics_process(false)
	src = Src.new()
	m.human.source = src
	m.human.auto_switch = false
	m.start_match()
	m._set_phase(Match.Phase.PLAYING)
	_run()
	if violations > 0:
		problems.append("the ball was in a keeper's hands outside his area on %d ticks" % violations)
	if problems.is_empty():
		print("KEEPER OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _step(n := 1) -> void:
	for i in n:
		m._physics_process(1.0 / 60.0)
		for p in parked:
			p.teleport(parked[p], 0.0)
		var o = m.ball.owner_player
		if m.ball.held and o != null and o.keeper and m.phase == Match.Phase.PLAYING:
			var side: int = -m.teams[o.team].attack_dir
			if not Pitch.in_penalty_area(o.position, side, 0.5) or not Pitch.in_penalty_area(Vector3(m.ball.position.x, 0, m.ball.position.z), side, 0.6):
				violations += 1


func _clear_pitch(keep: Array) -> void:
	var i := 0
	parked.clear()
	for p in m.players:
		if p in keep:
			continue
		parked[p] = Vector3(-50.0 + float(i % 22) * 4.5, 0.0, 39.5 if p.team == 0 else -39.5)
		p.teleport(parked[p], 0.0)
		i += 1


## team 1's keeper defends the goal at x = +52.5 (penalty area from x = 36)
func _keeper() -> Footballer:
	return m.teams[1].keeper()


func _scene(gk_pos: Vector3, ball_pos: Vector3, ball_vel: Vector3, touched_by: Footballer, keep: Array = []) -> Footballer:
	var gk := _keeper()
	var me: Footballer = m.teams[0].players[7]
	var k2 := keep.duplicate()
	k2.append_array([gk, me])
	_clear_pitch(k2)
	gk.teleport(gk_pos, -PI * 0.5)
	me.teleport(Vector3(-20, 0, 20), 0.0)
	m.human.switch_to(me, true)
	m.phase = Match.Phase.PLAYING
	m.ball.place(ball_pos)
	m.ball.kick(ball_vel, Vector3(ball_vel.z, 0, -ball_vel.x) / Ball.RADIUS if ball_pos.y < 0.2 else Vector3.ZERO, touched_by)
	m.last_play = {"player": touched_by, "kind": "pass"}
	return gk


func _run() -> void:
	var opp: Footballer = m.teams[0].players[9]
	var mate: Footballer = m.teams[1].players[5]
	# 1. through ball outside the box: he comes out and plays it with his feet
	var gk := _scene(Vector3(40, 0, 0), Vector3(20, Ball.RADIUS, 0), Vector3(7.0, 0, 0), opp)
	var caught := false
	for i in 240:
		_step()
		caught = caught or m.ball.held
		if m.ball.owner_player == gk or m.ball.position.x > 36.0:
			break
	print("ball rolling to the keeper outside his area: owner=%s held=%s ball x=%.1f keeper x=%.1f" % [
		m.ball.owner_player.display_name if m.ball.owner_player else "-", str(m.ball.held), m.ball.position.x, gk.position.x])
	if m.ball.owner_player == gk and m.ball.position.x < 36.0 and caught:
		problems.append("keeper picked the ball up outside his area")
	# 2. same ball inside the area: he gathers it in his hands
	gk = _scene(Vector3(49, 0, 0), Vector3(36, Ball.RADIUS, 1), Vector3(9.0, 0, 0), opp)
	caught = false
	for i in 200:
		_step()
		if m.ball.held and m.ball.owner_player == gk:
			caught = true
			break
	print("ball rolling to the keeper inside his area: caught=%s" % str(caught))
	if not caught:
		problems.append("keeper did not gather an easy ball inside his area")
	# 3. shot from range while he is far off his line: no diving with the hands
	gk = _scene(Vector3(33, 0, 0), Vector3(15, 0.4, 0.5), Vector3(26.0, 2.0, 0.0), opp)
	var dived := [false]
	var cb := func(kind, data):
		if kind == "dive" and data.get("player") == gk:
			dived[0] = true
	m.match_event.connect(cb)
	caught = false
	for i in 90:
		_step()
		caught = caught or (m.ball.held and m.ball.owner_player == gk)
	m.match_event.disconnect(cb)
	print("shot while the keeper is 3 m outside his area: dived=%s caught=%s ball=%s" % [str(dived[0]), str(caught), str(m.ball.position)])
	if dived[0] or caught:
		problems.append("keeper used his hands outside the area against a long shot")
	# 4. human keeper with the ball in his hands walks to the edge of the area
	m.human.team = m.teams[1]
	gk = _scene(Vector3(45, 0, 0), Vector3(45.4, 1.0, 0), Vector3.ZERO, gk)
	m.actions.keeper_catch(gk)
	m.human.switch_to(gk, true)
	src.stick = Vector2(-1, 0)   # towards the halfway line (-x)
	_step(240)
	src.stick = Vector2.ZERO
	print("keeper carrying the ball in his hands towards the halfway line: x=%.1f held=%s" % [gk.position.x, str(m.ball.held)])
	if gk.position.x < 36.0 - 0.5 and m.ball.held:
		problems.append("keeper walked out of the area with the ball in his hands")
	m.human.team = m.teams[0]
	m.ball.held = false
	m.ball.owner_player = null
	# 5. deliberate back pass from a team-mate: he must play it with his feet
	gk = _scene(Vector3(49, 0, 0), Vector3(38, Ball.RADIUS, 0), Vector3(8.0, 0, 0), mate, [mate])
	caught = false
	for i in 200:
		_step()
		caught = caught or (m.ball.held and m.ball.owner_player == gk)
		if m.ball.owner_player == gk:
			break
	print("back pass: keeper owner=%s caught with hands=%s" % [str(m.ball.owner_player == gk), str(caught)])
	if caught:
		problems.append("keeper handled a deliberate back pass")
