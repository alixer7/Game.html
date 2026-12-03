extends SceneTree
## The eFootball-style touch controls end to end: simulated fingers on the real
## TouchControls drive the human team (headless) and every gesture must play
## what the button promises:
##  - tap PASS / THROUGH / SHOOT, flick PASS up / down (lofted) and right (driven
##    lofted), THROUGH up (lofted through) and left (driven through), SHOOT up
##    (finesse) and down (chip)
##  - the icons / labels follow attack and defence and preview a flick live
##  - defence: PRESS held closes down; flicked up = team pressure, down = keeper
##    charges out; a flick on SWITCH picks the team-mate that way
## usage: godot --headless --path . -s res://tests/touch_test.gd

var m: Match
var tc: TouchControls
var problems: Array = []
var parked := {}
var kicks: Array = []
var events: Array = []


func _initialize() -> void:
	seed(5)
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 1, "half_minutes": 30.0, "human_team": 0, "quality": 0})
	m.set_physics_process(false)
	tc = TouchControls.new()
	tc.human = m.human
	tc.haptics = false
	tc.blur = false
	root.add_child(tc)
	tc.set_size(Vector2(1600, 720))
	tc._relayout()
	m.human.source = tc
	m.human.auto_switch = false
	m.start_match()
	m._set_phase(Match.Phase.PLAYING)
	m.match_event.connect(_on_event)
	_run()
	if problems.is_empty():
		print("TOUCH OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _on_event(kind: String, data: Dictionary) -> void:
	events.append(kind)
	if kind == "kick" and data.get("player") != null and data["player"].team == 0:
		kicks.append({"kind": data["kind"], "vel": m.ball.vel, "spin": m.ball.spin})


func _step(n := 1) -> void:
	for i in n:
		m._physics_process(1.0 / 60.0)
		for p in parked:
			p.teleport(parked[p], 0.0)


func _check(ok: bool, what: String) -> void:
	if not ok:
		problems.append(what)


func _clear_pitch(keep: Array) -> void:
	var i := 0
	parked.clear()
	for p in m.players:
		if p in keep:
			continue
		parked[p] = Vector3(-50.0 + float(i % 22) * 4.5, 0.0, 39.5 if p.team == 0 else -39.5)
		p.teleport(parked[p], 0.0)
		i += 1


## our no. 8 on the ball at `pos` facing +x (upfield), a team-mate 18 m ahead
func _on_ball(pos: Vector3, keep_keeper := false) -> Footballer:
	var t: Team = m.teams[0]
	var p: Footballer = t.players[7]
	var mate: Footballer = t.players[9]
	p.teleport(pos, PI * 0.5)
	mate.teleport(pos + Vector3(18, 0, 3), -PI * 0.5)
	mate.stop_move()
	var keep := [p, mate]
	if keep_keeper:
		keep.append(m.teams[1].keeper())
	_clear_pitch(keep)
	m.ball.place(p.position + p.forward() * 0.45)
	m.actions.claim(p, p.forward())
	m.ball.vel = Vector3.ZERO
	m.ball.spin = Vector3.ZERO
	m.human.switch_to(p, true)
	m.human.queued = {}
	m.phase = Match.Phase.PLAYING
	_step(2)
	return p


## a finger on `btn`, dragged `drag` button radii over a few frames, held a
## little and lifted. Returns what live_action showed just before the lift.
func _gesture(btn: String, drag: Vector2, hold := 12) -> String:
	var c: Vector2 = tc._layout[btn][0]
	var r: float = tc._layout[btn][1]
	tc._touch_down(0, c)
	_step(2)
	for i in 4:
		tc._touch_drag(0, c + drag * r * float(i + 1) / 4.0)
		_step(1)
	_step(hold)
	var shown := tc.live_action(btn)
	tc._touch_up(0, c + drag * r)
	return shown


## the kick our team plays within a second, or {}
func _kick() -> Dictionary:
	kicks.clear()
	for i in 60:
		_step()
		if not kicks.is_empty():
			return kicks[0]
	return {}


static func _elev(v: Vector3) -> float:
	return rad_to_deg(atan2(v.y, Vector2(v.x, v.z).length()))


func _run() -> void:
	# ---- attack: labels
	_on_ball(Vector3(-10, 0, 0))
	var labels := []
	for b in ["A", "B", "Y", "X", "R"]:
		labels.append(tc.live_action(b))
	print("attack buttons: ", labels)
	_check(labels == ["pass", "shoot", "through", "lob", "dash"], "attack labels %s" % str(labels))
	# ---- passes
	var cases := [
		["A", Vector2.ZERO, "pass", "tap PASS"],
		["A", Vector2(0, -1), "lob", "PASS flicked up"],
		["A", Vector2(0, 1), "lob", "PASS flicked down"],
		["A", Vector2(1, 0), "lob_low", "PASS flicked right"],
		["A", Vector2(-1, 0), "pass", "PASS flicked left"],
		["A", Vector2(0.15, -0.3), "pass", "PASS nudged (no flick)"],
		["Y", Vector2.ZERO, "through", "tap THROUGH"],
		["Y", Vector2(0, -1), "through_lob", "THROUGH flicked up"],
		["Y", Vector2(-1, 0), "through_lob_low", "THROUGH flicked left"],
		["X", Vector2.ZERO, "lob", "tap LOFTED"],
	]
	var elev := {}
	for cs in cases:
		_on_ball(Vector3(-10, 0, 0))
		var shown := _gesture(cs[0], cs[1])
		var k := _kick()
		var kind: String = k.get("kind", "none")
		var e := _elev(k.get("vel", Vector3.ZERO))
		elev[cs[3]] = e
		print("%-24s -> button showed %-16s kick %-16s %.1f m/s, %.0f deg up" % [cs[3], shown, kind, (k.get("vel", Vector3.ZERO) as Vector3).length(), e])
		_check(kind == cs[2], "%s played %s (expected %s)" % [cs[3], kind, cs[2]])
		var expect_shown: String = cs[2]
		_check(shown == expect_shown, "%s: the button showed %s while dragged (expected %s)" % [cs[3], shown, expect_shown])
	_check(elev["tap PASS"] < 6.0, "a tapped pass left the ground (%.0f deg)" % elev["tap PASS"])
	_check(elev["PASS flicked up"] > 18.0, "lofted pass too flat (%.0f deg)" % elev["PASS flicked up"])
	_check(elev["PASS flicked right"] > 6.0 and elev["PASS flicked right"] < elev["PASS flicked up"], "driven lofted pass should be lower than lofted (%.0f vs %.0f deg)" % [elev["PASS flicked right"], elev["PASS flicked up"]])
	# ---- shots, 20 m out
	var shots := {}
	for sc in [[Vector2.ZERO, "shot"], [Vector2(0, -1), "finesse"], [Vector2(0, 1), "chip"]]:
		_on_ball(Vector3(32, 0, 4), true)
		var shown2 := _gesture("B", sc[0], 20)
		var k2 := _kick()
		shots[sc[1]] = k2
		var v: Vector3 = k2.get("vel", Vector3.ZERO)
		var sp: Vector3 = k2.get("spin", Vector3.ZERO)
		print("SHOOT %-8s -> button showed %-8s kick %-6s %.1f m/s, %.0f deg up, side spin %.0f" % [sc[1], shown2, k2.get("kind", "none"), v.length(), _elev(v), absf(sp.y)])
		_check(k2.get("kind", "") == "shot", "SHOOT (%s) did not shoot" % sc[1])
		_check(shown2 == ("shoot" if sc[1] == "shot" else sc[1]), "SHOOT %s: button showed %s" % [sc[1], shown2])
	_check(absf((shots["finesse"].get("spin", Vector3.ZERO) as Vector3).y) > 20.0, "flicked-up shot is not curled")
	_check(_elev(shots["chip"].get("vel", Vector3.ZERO)) > 30.0, "flicked-down shot is not a chip")
	_check(absf((shots["shot"].get("spin", Vector3.ZERO) as Vector3).y) < 5.0, "a plain shot was curled")
	# ---- the ball lost while a pass is charged: the kick is called off
	_on_ball(Vector3(-10, 0, 0))
	var ca: Vector2 = tc._layout["A"][0]
	tc._touch_down(0, ca)
	_step(10)
	var charged: String = m.human.charging
	var thief: Footballer = m.teams[1].players[8]
	parked.erase(thief)
	thief.teleport(m.ball.position + Vector3(0.6, 0, 0), -PI * 0.5)
	m.actions.claim(thief, thief.forward())
	_step(3)
	print("charging %s, then the ball is lost: charging '%s', PASS button now %s" % [charged, m.human.charging, tc.live_action("A")])
	_check(charged == "pass" and m.human.charging == "" and tc.live_action("A") == "switch", "a charged pass survives losing the ball")
	kicks.clear()
	tc._touch_up(0, ca)
	_step(20)
	_check(kicks.is_empty(), "letting go after losing the ball still kicked")
	# ---- defence
	var me := _defend()
	labels = []
	for b in ["A", "B", "Y", "X", "R"]:
		labels.append(tc.live_action(b))
	print("defence buttons: ", labels)
	_check(labels[0] == "switch" and labels[1] in ["slide", "clear"] and labels[2] == "pressure" and labels[3] == "matchup", "defence labels %s" % str(labels))
	# PRESS held: he closes the carrier down
	var carrier: Footballer = m.ball.owner_player
	var c: Vector2 = tc._layout["Y"][0]
	tc._touch_down(1, c)
	var d0: float = me.position.distance_to(carrier.position)
	_step(72)
	var d1: float = me.position.distance_to(carrier.position) if m.ball.owner_player == carrier else 0.0
	print("PRESS held 1.2 s: pressure=%s, gap to the carrier %.1f -> %.1f m%s" % [str(m.human.pressure), d0, d1, "" if m.ball.owner_player == carrier else " (ball won / lost by him)"])
	_check(m.human.pressure, "holding PRESS does not press")
	_check(d1 < d0 - 3.0, "PRESS did not close the carrier down")
	tc._touch_up(1, c)
	_step(2)
	_check(not m.human.pressure, "PRESS still on after letting go")
	# flick up: team pressure
	me = _defend()
	events.clear()
	var shown3 := _gesture("Y", Vector2(0, -1), 4)
	_step(2)
	print("PRESS flicked up -> button showed %s, team pressing %s" % [shown3, str(m.team_ai[0].team_pressing())])
	_check(shown3 == "team_press", "PRESS flicked up showed %s" % shown3)
	_check("team_press" in events and m.team_ai[0].team_pressing(), "PRESS flicked up did not call team pressure")
	# flick down: the keeper charges out
	me = _defend()
	events.clear()
	var shown4 := _gesture("Y", Vector2(0, 1), 4)
	_step(2)
	print("PRESS flicked down -> button showed %s, keeper charging %s" % [shown4, str(not m.keeper_ai._charge.is_empty())])
	_check(shown4 == "keeper_charge", "PRESS flicked down showed %s" % shown4)
	_check("keeper_charge" in events and not m.keeper_ai._charge.is_empty(), "PRESS flicked down did not send the keeper out")
	# SWITCH flicked towards a team-mate (no camera: screen right = +x, up = -z)
	for sw in [[Vector2(1, 0), Vector3(14, 0, 0), "right"], [Vector2(0, -1), Vector3(0, 0, -14), "up"], [Vector2(-1, 0), Vector3(-14, 0, 0), "left"]]:
		me = _defend()
		var mate: Footballer = m.teams[0].players[3]
		parked.erase(mate)
		mate.teleport(me.position + sw[1], 0.0)
		var others: Footballer = m.teams[0].players[4]
		parked.erase(others)
		others.teleport(me.position - sw[1] * 0.6, 0.0)
		m.human.switch_cd = 0.0
		_gesture("A", sw[0], 2)
		_step(2)
		print("SWITCH flicked %-5s -> now controlling %s (team-mate that way: %s)" % [sw[2], m.human.player.display_name, mate.display_name])
		_check(m.human.player == mate, "SWITCH flicked %s picked %s" % [sw[2], m.human.player.display_name])
	# ---- set pieces: the buttons name what they will do
	parked.clear()
	var setps := [
		["penalty", Pitch.penalty_spot(1), ["shoot", "shoot", "shoot", "shoot"], {"B": [Vector2(0, 1), "chip"], "A": [Vector2(0, -1), "shoot"]}],
		["corner", Vector3(Pitch.HALF_LENGTH, 0, Pitch.HALF_WIDTH), ["pass", "cross", "through", "cross"], {"A": [Vector2(0, -1), "cross"]}],
		["throw_in", Vector3(10, 0, Pitch.HALF_WIDTH), ["throw", "throw", "throw", "throw"], {}],
		["free_kick", Vector3(30, 0, 5), ["pass", "finesse", "through", "lob"], {"B": [Vector2(0, 1), "chip"]}],
	]
	for st in setps:
		m._begin_restart({"type": st[0], "team": 0, "pos": st[1]})
		for i in 20:
			_step()
			if m.phase == Match.Phase.SET_PIECE:
				break
		var got := []
		for b in ["A", "B", "Y", "X"]:
			got.append(tc.live_action(b))
		var flicks := {}
		for b in st[3]:
			flicks[b] = m.human.flick_action(b, st[3][b][0] * 1.5)
			_check(flicks[b] == st[3][b][1], "%s: %s flicked shows %s (expected %s)" % [st[0], b, flicks[b], st[3][b][1]])
		print("%-9s taker=%s buttons %s  flicks %s" % [st[0], str(m.human.player == m.set_piece.taker), str(got), str(flicks)])
		_check(m.phase == Match.Phase.SET_PIECE and m.human.player == m.set_piece.taker, "%s: not at the set piece with the taker" % st[0])
		_check(got == st[2], "%s buttons %s (expected %s)" % [st[0], str(got), str(st[2])])
		m.phase = Match.Phase.PLAYING
	# ---- events carry the flick; reset releases everything
	tc._touch_down(3, tc._layout["X"][0])
	var evs := tc.consume_events()
	tc.reset()
	var evs2 := tc.consume_events()
	_check(evs.size() == 1 and evs[0][1] == true, "press event %s" % str(evs))
	_check(evs2.size() == 1 and evs2[0][0] == "X" and evs2[0][1] == false and evs2[0].size() == 3, "reset released %s" % str(evs2))


## an opponent on the ball 9 m in front of our no. 6 (whom we control)
func _defend() -> Footballer:
	var t: Team = m.teams[0]
	var me: Footballer = t.players[5]
	var opp: Footballer = m.teams[1].players[9]
	me.teleport(Vector3(-20, 0, 0), PI * 0.5)
	me.stop_move()
	opp.teleport(Vector3(-11, 0, 0), -PI * 0.5)
	opp.stop_move()
	_clear_pitch([me, opp, t.keeper()])
	t.keeper().teleport(Vector3(-50, 0, 0), PI * 0.5)
	m.ball.place(opp.position + opp.forward() * 0.45)
	m.actions.claim(opp, opp.forward())
	m.ball.vel = Vector3.ZERO
	m.human.switch_to(me, true)
	m.human.pressure = false
	m.human.contain = false
	m.team_ai[0].team_press_until = -1.0
	m.keeper_ai._charge.clear()
	m.phase = Match.Phase.PLAYING
	_step(2)
	return me
