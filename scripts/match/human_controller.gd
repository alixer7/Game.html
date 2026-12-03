class_name HumanController
extends RefCounted
## Turns touch / keyboard / gamepad input into actions for the controlled player:
## analog 360-degree movement relative to the camera, sprint, context-sensitive buttons
## (attack: pass / through ball / shoot / lob-cross; defence: switch / tackle / slide /
## contain). Kicks are executed the moment the button is released (power = how long it
## was held), buffered first-time passes / shots / headers, switching to the receiver
## the moment a pass leaves the foot and to the best-placed defender.
##
## Passing is manual: the stick aims, the gauge sets how far the ball travels at a
## good receiving pace. The game only nudges the pass PASS_ASSIST (10%) of the way
## towards the ideal ball to the team-mate being aimed at (direction and weight).

const CHARGE_TIME := 0.9
const MIN_POWER := {"pass": 0.12, "through": 0.15, "shoot": 0.3, "lob": 0.2, "lob_low": 0.2, "through_lob": 0.2,
	"through_lob_low": 0.2, "finesse": 0.3, "chip": 0.25}
const PASS_ASSIST := 0.10
# gauge 0..1 -> distance (m) at which the ball still has a good receiving pace
# (ground passes), lands (lofted balls) or is met (crosses, throws)
const PASS_RANGE := {"pass": Vector2(4.0, 45.0), "through": Vector2(8.0, 42.0), "lob": Vector2(12.0, 58.0),
	"lob_low": Vector2(12.0, 52.0), "through_lob": Vector2(10.0, 48.0), "through_lob_low": Vector2(10.0, 45.0),
	"cross": Vector2(14.0, 48.0), "throw": Vector2(6.0, 34.0), "punt": Vector2(30.0, 62.0), "throw_in": Vector2(5.0, 26.0)}
const THROUGH_KINDS := ["through", "through_lob", "through_lob_low"]
const LOFTED_KINDS := ["lob", "lob_low", "cross", "punt"]

var m
var team: Team
var player: Footballer = null
var source = null              # get_stick() -> Vector2, consume_events() -> Array[[btn, pressed]], is_held(btn) -> bool
var camera: Camera3D = null
var stick := Vector2.ZERO
var move_dir := Vector3.ZERO
var move_mag := 0.0
var charging := ""
var charge_t := 0.0
var power := 0.0
var last_power := 0.0
var queued: Dictionary = {}
var switch_cd := 0.0
var auto_switch := true
var contain := false
var sprint_held := false
var attack_mode := true
var aim: Dictionary = {}       # live pass preview while charging: {kind, target, receiver, ideal_pw}
var pressure := false          # PRESSURE held in defence: close the carrier down
var _press_tackle_cd := 0.0


func _init(p_match, p_team: Team) -> void:
	m = p_match
	team = p_team


static func _flat(v: Vector3) -> Vector3:
	return Vector3(v.x, 0.0, v.z)


# =====================================================================
# per tick
# =====================================================================

func update(dt: float) -> void:
	_ensure_player()
	if player == null:
		return
	_read_stick()
	switch_cd = maxf(0.0, switch_cd - dt)
	attack_mode = _attack_mode()
	_press_tackle_cd = maxf(0.0, _press_tackle_cd - dt)
	# events: [button, pressed] or [button, pressed, swipe]; the swipe is the
	# flick of the finger off the button on release, in button radii (screen axes)
	var evs: Array = source.consume_events() if source != null else []
	for e in evs:
		if e[1]:
			_press(e[0])
		else:
			_release(e[0], e[2] if e.size() > 2 else Vector2.ZERO)
	sprint_held = source.is_held("R") if source != null else false
	# the ball lost to an opponent: the kick being charged is called off
	var o = m.ball.owner_player
	if charging != "" and o != null and o.team != team.index:
		charging = ""
		charge_t = 0.0
		power = 0.0
	if charging != "":
		charge_t += dt
		power = clampf(charge_t / CHARGE_TIME, 0.0, 1.0)
	_update_aim()
	match m.phase:
		Match.Phase.PLAYING:
			_auto_switch()
			_drive()
			_try_queued()
			if queued.is_empty() and charging == "":
				_auto_receive()
		Match.Phase.SET_PIECE:
			# the taker stands still (or steps up to the ball once he has chosen)
			m.set_piece_steer(player)
		_:
			m.set_piece_steer(player)


func _ensure_player() -> void:
	if player == null or not is_instance_valid(player) or player.sent_off or not (player in team.players):
		var p := _best_switch_target(null)
		if p != null:
			switch_to(p, true)


func _read_stick() -> void:
	stick = source.get_stick() if source != null else Vector2.ZERO
	if stick.length() > 1.0:
		stick = stick.normalized()
	var right := Vector3(1.0, 0.0, 0.0)
	var fwd := Vector3(0.0, 0.0, -1.0)
	if camera != null and is_instance_valid(camera):
		var b := camera.global_transform.basis
		right = _flat(b.x).normalized()
		fwd = _flat(-b.z).normalized()
		if fwd.length() < 0.1:
			fwd = _flat(b.y).normalized()
	var d := right * stick.x + fwd * (-stick.y)
	move_mag = clampf(stick.length(), 0.0, 1.0)
	move_dir = d.normalized() if d.length() > 1e-3 else Vector3.ZERO


func _attack_mode() -> bool:
	var ball: Ball = m.ball
	if m.phase == Match.Phase.SET_PIECE:
		return m.set_piece.team_idx == team.index
	var o = ball.owner_player
	if o != null:
		return o.team == team.index
	if ball.last_touch_team == team.index:
		return true
	return m.loose_ball_team() == team.index


## stick direction for a first touch (Vector3.ZERO = let the game decide)
func touch_dir(p: Footballer) -> Vector3:
	if p == player and move_mag > 0.25:
		return move_dir
	return Vector3.ZERO


# =====================================================================
# movement
# =====================================================================

func _drive() -> void:
	var p := player
	if p.state == Footballer.State.DOWN:
		return
	var ball: Ball = m.ball
	var carrier = ball.owner_player
	if pressure and carrier != null and carrier.team != team.index and not contain:
		_pressure_drive(p, carrier)
		return
	if contain and carrier != null and carrier.team != team.index:
		var face: Vector3 = carrier.position - p.position
		if move_mag > 0.1:
			p.set_strafe(move_dir, lerpf(1.5, 4.4, move_mag), face)
		else:
			var own_goal := team.own_goal()
			var gs: Vector3 = carrier.position + _flat(own_goal - carrier.position).normalized() * 1.8
			var d := _flat(gs - p.position)
			p.set_strafe(d, clampf(d.length() * 2.5, 0.0, 4.4), face)
		return
	# a pass is on its way to him: the ball comes to him, so he only steps onto its
	# line and waits for it facing it (or goes to meet it if it would stop short or
	# an opponent would get there first). Meanwhile the stick chooses where his
	# first touch takes the ball; sprint + stick lets him run freely instead.
	if carrier == null and not ball.held and m.pass_receiver(team.index) == p and not (sprint_held and move_mag > 0.2):
		var rp: Array = m.team_ai[team.index].receive_point(p)
		var to := _flat(rp[0] - p.position)
		var d := to.length()
		var to_ball := _flat(ball.position - p.position)
		if to_ball.length() < 1.5:
			p.set_move(to_ball, clampf(to_ball.length() * 2.5, 0.0, 3.0), false)
		elif d < 0.25:
			p.stop_move()
			p.face_towards(ball.position)
		elif d < 3.0:
			p.set_strafe(to, clampf(d * 3.0, 0.8, 4.5), to_ball)
		else:
			p.set_move(to, clampf(d * 1.6, 2.0, p.top_speed(true)), d > 6.0)
		p.tight_control = false
		return
	if move_mag > 0.1:
		var spd := lerpf(1.2, p.top_speed(false), smoothstep(0.1, 0.8, move_mag))
		if sprint_held:
			spd = p.top_speed(true)
		p.set_move(move_dir, spd, sprint_held)
	else:
		p.stop_move()
		if not p.has_ball():
			p.face_towards(ball.position)
	p.tight_control = p.has_ball() and not sprint_held and move_mag < 0.65


## PRESSURE held: he closes the carrier down from the goal side (the stick can
## bias the approach) and steps in to take the ball when it is within reach
func _pressure_drive(p: Footballer, carrier: Footballer) -> void:
	var ball: Ball = m.ball
	var own_goal := team.own_goal()
	var cp: Vector3 = carrier.position + carrier.vel * 0.3
	var gside: Vector3 = cp + _flat(own_goal - cp).normalized() * 1.0
	var d := _flat(gside - p.position)
	if move_mag > 0.3:
		d = d.normalized() * maxf(d.length(), 1.0) * 0.65 + move_dir * maxf(d.length(), 1.0) * 0.35
	var face: Vector3 = _flat(carrier.position - p.position)
	if d.length() < 2.2:
		p.set_strafe(d, clampf(d.length() * 3.0, 0.5, 5.0), face)
	else:
		p.set_move(d, p.top_speed(true), d.length() > 3.0)
	var bd := _flat(ball.position - p.position).length()
	if bd < 1.7 and ball.position.y < 0.7 and _press_tackle_cd <= 0.0 and p.can_act():
		if m.actions.tackle(p, false):
			_press_tackle_cd = 1.0
	p.tight_control = false


func _auto_receive() -> void:
	var ball: Ball = m.ball
	if ball.owner_player != null or ball.held or player.state != Footballer.State.MOVE:
		return
	var rel := _flat(ball.position - player.position)
	if rel.length() > 9.0:
		return
	m.actions.try_receive(player, touch_dir(player))


# =====================================================================
# buttons
# =====================================================================

static func _attack_kind(btn: String) -> String:
	match btn:
		"A":
			return "pass"
		"B":
			return "shoot"
		"Y":
			return "through"
		"X":
			return "lob"
	return ""


## the variant a flick of the button plays (eFootball style): PASS up / down =
## lofted pass (a cross from wide), right = driven lofted pass; THROUGH up / down
## = lofted through ball, left = driven lofted through ball; SHOOT up = finesse
## (curled) shot, down = chip
static func flick_kind(kind: String, swipe: Vector2) -> String:
	if swipe.length() < 1.0:
		return kind
	var vertical := absf(swipe.y) >= absf(swipe.x)
	match kind:
		"pass":
			if vertical:
				return "lob"
			return "lob_low" if swipe.x > 0.0 else "pass"
		"through":
			if vertical:
				return "through_lob"
			return "through_lob_low" if swipe.x < 0.0 else "through"
		"shoot":
			if vertical:
				return "finesse" if swipe.y < 0.0 else "chip"
	return kind


## what each button does right now (icons and labels of the on-screen buttons)
func button_action(btn: String) -> String:
	if btn == "R":
		return "dash"
	if _attack_buttons(btn):
		return _shown_kind(_attack_kind(btn))
	match btn:
		"A":
			return "switch"
		"B":
			return "clear" if _can_clear() else "slide"
		"Y":
			return "pressure"
		"X":
			return "matchup"
	return ""


## ... and what it does if let go with the flick `swipe` (the same as a tap when
## the button has no variant that way)
func flick_action(btn: String, swipe: Vector2) -> String:
	var base := button_action(btn)
	if swipe.length() < 1.0 or btn == "R":
		return base
	if _attack_buttons(btn):
		return _shown_kind(flick_kind(_attack_kind(btn), swipe))
	if btn == "Y" and absf(swipe.y) > absf(swipe.x):
		return "team_press" if swipe.y < 0.0 else "keeper_charge"
	return base


## the button plays its attacking kick (also a kick still being charged on it)
func _attack_buttons(btn: String) -> bool:
	return attack_mode or _is_taker() or (charging != "" and charging == _attack_kind(btn))


func _is_taker() -> bool:
	return m.phase == Match.Phase.SET_PIECE and player != null and player == m.set_piece.taker


## the kick a button's kind turns into here (at set pieces, with the ball in the
## keeper's hands, crossing from wide), named as the buttons should show it
func _shown_kind(kind: String) -> String:
	if kind == "" or player == null:
		return kind
	var ball: Ball = m.ball
	if _is_taker():
		match m.set_piece.kind:
			"penalty":
				return "chip" if kind == "chip" else "shoot"
			"throw_in":
				return "throw"
			"corner":
				if kind in ["lob", "lob_low", "shoot", "finesse", "chip"]:
					return "cross"
			"free_kick":
				if kind == "shoot":
					return "finesse"
	if ball.held and ball.owner_player == player and player.keeper:
		return "throw" if kind == "pass" else "punt"
	if kind in ["shoot", "finesse", "chip"]:
		return kind
	return pass_kind(player, kind)


## a loose ball at his feet in defence: SHOOT clears it instead of sliding
func _can_clear() -> bool:
	var ball: Ball = m.ball
	if player == null or ball.owner_player != null or ball.held:
		return false
	return _flat(ball.position - player.position).length() < 2.6 and ball.position.y < 1.0


func _press(btn: String) -> void:
	if btn == "R":
		return
	var setp: bool = m.phase == Match.Phase.SET_PIECE and player == m.set_piece.taker
	if m.phase != Match.Phase.PLAYING and not setp:
		return
	if attack_mode or setp:
		var k := _attack_kind(btn)
		if k != "":
			charging = k
			charge_t = 0.0
			power = 0.0
		return
	match btn:
		"B":
			if _can_clear():
				_execute("clear", 1.0)
			else:
				m.actions.tackle(player, true)
		"Y":
			pressure = true
		"X":
			contain = true


func _release(btn: String, swipe := Vector2.ZERO) -> void:
	if btn == "X":
		contain = false
	if btn == "Y" and pressure:
		pressure = false
		if not attack_mode and m.phase == Match.Phase.PLAYING and swipe.length() >= 1.0 and absf(swipe.y) > absf(swipe.x):
			if swipe.y < 0.0:
				# flick up: the whole team presses
				m.team_ai[team.index].start_team_press()
				m.match_event.emit("team_press", {"team": team.index})
			else:
				# flick down: the goalkeeper rushes out
				m.keeper_ai.charge(team.keeper())
				m.match_event.emit("keeper_charge", {"team": team.index})
		return
	if btn == "A" and not attack_mode and charging == "":
		if m.phase == Match.Phase.PLAYING:
			if swipe.length() >= 1.0:
				switch_towards(screen_to_world(swipe))
			else:
				manual_switch()
		return
	var k := _attack_kind(btn)
	if k == "" or charging != k:
		return
	k = flick_kind(k, swipe)
	var pw := maxf(power, float(MIN_POWER.get(k, 0.2)))
	last_power = pw
	charging = ""
	charge_t = 0.0
	power = 0.0
	_execute(k, pw)


func _execute(kind: String, pw: float) -> void:
	var p := player
	var dir := move_dir if move_mag > 0.2 else p.forward()
	if m.phase == Match.Phase.SET_PIECE:
		if p == m.set_piece.taker:
			_take_set_piece(kind, pw, dir)
		return
	if m.phase != Match.Phase.PLAYING:
		return
	if m.actions.can_kick(p) and (m.ball.owner_player == null or m.ball.owner_player == p):
		if _do(kind, pw, dir):
			return
	# not on the ball yet: buffer it as a first-time action
	queued = {"kind": kind, "pw": pw, "dir": dir, "time": m.ball.sim_time}


func _do(kind: String, pw: float, dir: Vector3) -> bool:
	var p := player
	var acts = m.actions
	var ball: Ball = m.ball
	if kind in ["shoot", "finesse", "chip"] and not (ball.held and ball.owner_player == p):
		if kind == "chip":
			return acts.shoot(p, chip_target(p, dir), pw, false, true)
		return acts.shoot(p, shot_target(p, dir, pw), pw, kind == "finesse")
	if kind == "clear":
		return acts.pass_ball(p, null, _clear_target(p, dir), "clear", 1.0)
	var pk := pass_kind(p, kind)
	var res := manual_pass(p, pk, pw, dir)
	return acts.pass_ball(p, res[1], res[0], pk, pw, true)


func _try_queued() -> void:
	if queued.is_empty():
		return
	var ball: Ball = m.ball
	if ball.sim_time - float(queued["time"]) > 1.4:
		queued = {}
		return
	var o = ball.owner_player
	if o != null and o != player:
		queued = {}
		return
	var p := player
	if not p.can_act():
		return
	var kind: String = queued["kind"]
	var pw: float = queued["pw"]
	var dir: Vector3 = queued["dir"]
	if ball.owner_player == null and (ball.position.y > 1.2 or (ball.vel.y < 0.0 and ball.position.y > 0.9)):
		var ok := false
		if kind in ["shoot", "finesse", "chip"]:
			ok = m.actions.header(p, "shot", shot_target(p, dir, 0.8), pw)
		elif kind == "clear":
			ok = m.actions.header(p, "clear", _clear_target(p, dir), 1.0)
		else:
			ok = m.actions.header(p, "pass", manual_pass(p, "pass", pw, dir)[0], pw)
		if ok:
			queued = {}
		return
	if m.actions.can_kick(p):
		if _do(kind, pw, dir):
			queued = {}


# =====================================================================
# targeting
# =====================================================================

## the team-mate the stick is aiming at (for the pass assist and the preview)
func pick_receiver(p: Footballer, dir: Vector3, pw: float, kind: String) -> Footballer:
	var best: Footballer = null
	var best_s := -INF
	var pref := pass_distance(kind, pw)
	var ai = m.team_ai[team.index]
	for q in team.players:
		if q == p or q.sent_off:
			continue
		var to := _flat(q.position - p.position)
		var d := to.length()
		if d < 3.0:
			continue
		var ang := absf(dir.signed_angle_to(to, Vector3.UP))
		var cone := 1.1 if kind == "through" else 0.95
		if ang > cone:
			continue
		var s := -ang * 2.4 - absf(d - pref) * 0.022
		if kind == "through":
			s += clampf(q.vel.dot(dir) / 6.0, -0.3, 0.6)
		if q.keeper:
			s -= 1.0 if kind == "pass" else 3.0
		s += minf(ai._lane_clearance(p.position, q.position), 3.0) * 0.15
		if s > best_s:
			best_s = s
			best = q
	return best


func _crossing_position(p: Footballer) -> bool:
	var f := team.to_team(p.position)
	return f.x > 0.55 and absf(f.y) > 0.33


## which kick a pass button plays for this player in this position
func pass_kind(p: Footballer, kind: String) -> String:
	var ball: Ball = m.ball
	if ball.held and ball.owner_player == p and p.keeper:
		return "throw" if kind == "pass" else "punt"
	if m.phase == Match.Phase.SET_PIECE and m.set_piece.kind == "throw_in" and p == m.set_piece.taker:
		return "throw_in"
	if kind == "lob" and _crossing_position(p):
		return "cross"
	return kind


static func pass_distance(kind: String, pw: float) -> float:
	var r: Vector2 = PASS_RANGE.get(kind, PASS_RANGE["pass"])
	return lerpf(r.x, r.y, clampf(pw, 0.0, 1.0))


static func power_for_distance(kind: String, dist: float) -> float:
	var r: Vector2 = PASS_RANGE.get(kind, PASS_RANGE["pass"])
	return clampf((dist - r.x) / (r.y - r.x), 0.0, 1.0)


## The pass the human asked for: the stick's direction and the gauge's distance,
## nudged PASS_ASSIST of the way towards the ideal ball to the team-mate he is
## aiming at. Returns [target, receiver (or null), gauge value of the ideal pass].
func manual_pass(p: Footballer, kind: String, pw: float, dir: Vector3) -> Array:
	var ball: Ball = m.ball
	var from := _flat(ball.position)
	var aim_dir := _flat(dir).normalized() if _flat(dir).length() > 1e-3 else p.forward()
	var rk := "lob" if kind in LOFTED_KINDS else ("through" if kind in THROUGH_KINDS else "pass")
	var r := pick_receiver(p, aim_dir, pw, rk)
	var dist := pass_distance(kind, pw)
	var ideal_pw := -1.0
	if r != null:
		var to := _flat(ideal_pass_point(p, r, kind)) - from
		var d_ideal := to.length()
		if d_ideal > 0.5:
			aim_dir = aim_dir.rotated(Vector3.UP, aim_dir.signed_angle_to(to / d_ideal, Vector3.UP) * PASS_ASSIST)
			dist = lerpf(dist, d_ideal, PASS_ASSIST)
			ideal_pw = power_for_distance(kind, d_ideal)
	return [from + aim_dir * dist, r, ideal_pw]


## where the perfect pass to `r` goes: his feet when the ball gets there (half a
## stride of lead for a moving receiver), a few metres into his run for a
## through ball, onto him for lofted balls and crosses
func ideal_pass_point(p: Footballer, r: Footballer, kind: String) -> Vector3:
	var ball: Ball = m.ball
	var d := _flat(r.position - ball.position).length()
	if kind in THROUGH_KINDS:
		var run_dir: Vector3 = _flat(r.vel).normalized() if r.speed() > 2.0 else Vector3(float(team.attack_dir), 0.0, 0.0)
		return KickSolver.lead_target(ball.position, r.position, r.vel, 4.0, 1.1)[0] + run_dir * 3.0
	if kind in LOFTED_KINDS:
		return r.position + _flat(r.vel) * clampf(d / 17.0, 0.8, 3.0) * 0.8
	return KickSolver.lead_target(ball.position, r.position, r.vel, MatchActions.pass_arrive(d), 0.45)[0]


func _update_aim() -> void:
	aim = {}
	if charging == "" or charging == "shoot" or player == null:
		return
	var p := player
	var setp: bool = m.phase == Match.Phase.SET_PIECE and p == m.set_piece.taker
	if not setp and not (attack_mode and p.has_ball()):
		return
	var dir := move_dir if move_mag > 0.2 else p.forward()
	var btn := {"pass": "A", "through": "Y", "lob": "X"}.get(charging, "") as String
	var sw: Vector2 = source.get_swipe(btn) if source != null and source.has_method("get_swipe") else Vector2.ZERO
	var kind := pass_kind(p, flick_kind(charging, sw))
	var res := manual_pass(p, kind, maxf(power, float(MIN_POWER.get(kind, 0.1))), dir)
	aim = {"kind": kind, "target": res[0], "receiver": res[1], "ideal_pw": res[2]}


func shot_target(p: Footballer, dir: Vector3, pw: float) -> Vector3:
	var goal := team.opp_goal()
	var z: float
	if move_mag > 0.25:
		z = clampf(dir.z * 3.8, -3.15, 3.15)
	else:
		var k := team.opponent.keeper()
		z = -signf(k.position.z - p.position.z * 0.05 + 0.001) * 2.4
	var y := 0.25 + pw * pw * 1.85
	return Vector3(goal.x, y, z)


## a chip drops just under the bar, towards the side the stick points to
func chip_target(p: Footballer, dir: Vector3) -> Vector3:
	var goal := team.opp_goal()
	var z := clampf(dir.z * 2.5, -2.5, 2.5) if move_mag > 0.25 else 0.0
	return Vector3(goal.x, 0.0, z)


## a clearance: where the stick points (if it points away from our goal), else
## upfield towards the nearer touchline
func _clear_target(p: Footballer, dir: Vector3) -> Vector3:
	var up := Vector3(float(team.attack_dir), 0.0, 0.0)
	var d := dir if move_mag > 0.3 and dir.dot(up) > -0.2 else (up + Vector3(0.0, 0.0, signf(p.position.z + 0.01) * 0.9)).normalized()
	return Pitch.clamp_to_pitch(p.position + d * 40.0, 3.0)


# =====================================================================
# set pieces
# =====================================================================

func _take_set_piece(kind: String, pw: float, dir: Vector3) -> void:
	var sp = m.set_piece
	if sp.run_up.is_valid():
		return
	if sp.request_take(func(): return _set_piece_kick(kind, pw, dir)):
		sp.taken = true


func _set_piece_kick(kind: String, pw: float, dir: Vector3) -> bool:
	var sp = m.set_piece
	var p := player
	var acts = m.actions
	var ok := false
	match sp.kind:
		"throw_in":
			var res := manual_pass(p, "throw_in", pw, dir)
			ok = acts.pass_ball(p, res[1], res[0], "throw_in", pw, true)
		"penalty":
			if kind == "chip":
				ok = acts.shoot(p, chip_target(p, dir), pw, false, true)
			else:
				ok = acts.shoot(p, shot_target(p, dir, pw), pw, false)
		"free_kick":
			if kind in ["shoot", "finesse"]:
				ok = acts.shoot(p, shot_target(p, dir, pw), pw, true)
			else:
				ok = _do(kind, pw, dir)
		"corner":
			if kind in ["lob", "lob_low", "shoot", "finesse", "chip"]:
				ok = acts.pass_ball(p, null, _corner_target(sp, dir), "cross", pw)
			else:
				ok = _do(kind, pw, dir)
		_:
			ok = _do(kind, pw, dir)
	return ok


func _corner_target(sp, dir: Vector3) -> Vector3:
	var gx := signf(sp.spot.x) * Pitch.HALF_LENGTH
	var sx := signf(gx)
	var sz := signf(sp.spot.z)
	var zones := [Vector3(gx - sx * 5.5, 0.0, sz * 2.5), Vector3(gx - sx * 10.5, 0.0, 0.0), Vector3(gx - sx * 7.0, 0.0, -sz * 3.5)]
	if move_mag < 0.25:
		return zones[1]
	var aim_pt: Vector3 = sp.spot + dir * 26.0
	var best: Vector3 = zones[1]
	var bd := INF
	for z in zones:
		var d := _flat(z - aim_pt).length()
		if d < bd:
			bd = d
			best = z
	return best


func on_set_piece() -> void:
	var sp = m.set_piece
	contain = false
	pressure = false
	queued = {}
	charging = ""
	if sp.team_idx == team.index and sp.taker != null:
		switch_to(sp.taker, true)
	else:
		var best: Footballer = null
		var bd := INF
		for q in team.players:
			if q.keeper:
				continue
			var d: float = q.position.distance_to(sp.spot)
			if d < bd:
				bd = d
				best = q
		if best != null:
			switch_to(best, true)


# =====================================================================
# switching
# =====================================================================

func switch_to(p: Footballer, force := false) -> void:
	if p == null or p == player:
		return
	if not force and switch_cd > 0.0:
		return
	if player != null and is_instance_valid(player):
		player.controlled = false
		player.tight_control = false
	player = p
	p.controlled = true
	queued = {}
	switch_cd = 0.5
	m.match_event.emit("switch", {"player": p})


func manual_switch() -> void:
	switch_to(_best_switch_target(player), true)


## swipe on SWITCH: the team-mate in that direction from the current player
func switch_towards(world_dir: Vector3) -> void:
	if world_dir == Vector3.ZERO:
		manual_switch()
		return
	var best: Footballer = null
	var bs := -INF
	for q in team.players:
		if q == player or q.sent_off or q.keeper:
			continue
		var to := _flat(q.position - player.position)
		var d := to.length()
		if d < 1.0:
			continue
		var ang := absf(world_dir.signed_angle_to(to, Vector3.UP))
		if ang > 1.0:
			continue
		var s := -ang * 2.0 - d * 0.03
		if s > bs:
			bs = s
			best = q
	if best != null:
		switch_to(best, true)
	else:
		manual_switch()


## a direction on the screen (x right, y down) as a direction on the pitch
func screen_to_world(v: Vector2) -> Vector3:
	var right := Vector3(1.0, 0.0, 0.0)
	var fwd := Vector3(0.0, 0.0, -1.0)
	if camera != null and is_instance_valid(camera):
		var b := camera.global_transform.basis
		right = _flat(b.x).normalized()
		fwd = _flat(-b.z).normalized()
		if fwd.length() < 0.1:
			fwd = _flat(b.y).normalized()
	var d := right * v.x + fwd * (-v.y)
	return d.normalized() if d.length() > 1e-3 else Vector3.ZERO


func _best_switch_target(exclude) -> Footballer:
	var ball: Ball = m.ball
	var ref := ball.position
	if ball.owner_player != null:
		ref = ball.owner_player.position
	var best: Footballer = null
	var bd := INF
	for q in team.players:
		if q == exclude or q.sent_off or (q.keeper and team.players.size() > 1):
			continue
		var d: float = _flat(q.position - ref).length()
		if (q.position.x - ref.x) * team.attack_dir < 0.0:
			d *= 0.85
		if exclude != null and move_mag > 0.3:
			d -= _flat(q.position - exclude.position).normalized().dot(move_dir) * 6.0
		if d < bd:
			bd = d
			best = q
	return best


func _auto_switch() -> void:
	if not auto_switch or switch_cd > 0.0:
		return
	var ball: Ball = m.ball
	if ball.owner_player != null or ball.held:
		return
	if ball.last_touch_team == team.index and ball.sim_time - ball.last_kick_time < 0.25:
		return
	var ai = m.team_ai[team.index]
	var ch = ai.chaser
	if ch == null or ch == player or ch.keeper or ch.sent_off:
		return
	var mine: Array = ai.intercept(player)
	if ai.first_time + 0.6 < float(mine[0]):
		switch_to(ch)


func on_claim(p: Footballer) -> void:
	if p.team == team.index and p != player:
		switch_to(p, true)


## the receiver takes over the moment the ball leaves the passer's foot
func on_ball_played(p: Footballer, kind: String, receiver) -> void:
	if p.team != team.index:
		return
	aim = {}
	if receiver != null and is_instance_valid(receiver) and kind != "shot" and kind != "header_shot":
		switch_to(receiver, true)
		switch_cd = 0.8
