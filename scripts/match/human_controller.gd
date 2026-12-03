class_name HumanController
extends RefCounted
## Turns touch / keyboard / gamepad input into actions for the controlled player:
## analog 360-degree movement relative to the camera, sprint, context-sensitive buttons
## (attack: pass / through ball / shoot / lob-cross; defence: switch / tackle / slide /
## contain). Kicks are executed the moment the button is released (power = how long it
## was held), with assisted targeting, buffered first-time passes / shots / headers and
## automatic switching to the receiver / the best-placed defender.

const CHARGE_TIME := 0.9
const MIN_POWER := {"pass": 0.22, "through": 0.25, "shoot": 0.3, "lob": 0.3}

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
	var evs: Array = source.consume_events() if source != null else []
	for e in evs:
		if e[1]:
			_press(e[0])
		else:
			_release(e[0])
	sprint_held = source.is_held("R") if source != null else false
	if charging != "":
		charge_t += dt
		power = clampf(charge_t / CHARGE_TIME, 0.0, 1.0)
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
	# assisted receiving: the pass is for us and the stick is left alone, so go
	# and meet the ball (any stick input takes over immediately)
	if move_mag < 0.2 and carrier == null and not ball.held and m.pass_receiver(team.index) == p:
		var it: Array = m.team_ai[team.index].intercept(p)
		var pt: Vector3 = it[1]
		var to := _flat(pt - p.position)
		var d := to.length()
		var to_ball := _flat(ball.position - p.position)
		if to_ball.length() < 1.6 or d < 0.5:
			p.set_move(to_ball, clampf(to_ball.length() * 2.5, 0.0, 3.0), false)
		else:
			p.set_move(to, clampf(d * 1.8, 1.5, p.top_speed(d > 6.0)), d > 6.0)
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
		"A":
			manual_switch()
		"B":
			m.actions.tackle(player, true)
		"Y":
			m.actions.tackle(player, false)
		"X":
			contain = true


func _release(btn: String) -> void:
	if btn == "X":
		contain = false
	var k := _attack_kind(btn)
	if k == "" or charging != k:
		return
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
	if ball.held and ball.owner_player == p:
		if kind == "pass":
			var r0 := pick_receiver(p, dir, pw, "pass")
			if r0 != null:
				return acts.pass_ball(p, r0, r0.position, "throw", pw)
		return acts.pass_ball(p, null, _punt_target(p, dir, pw), "punt", pw)
	match kind:
		"pass":
			var r := pick_receiver(p, dir, pw, "pass")
			if r != null:
				return acts.pass_ball(p, r, r.position, "pass", pw)
			return acts.pass_ball(p, null, Pitch.clamp_to_pitch(p.position + dir * lerpf(8.0, 30.0, pw), -1.0), "pass", pw)
		"through":
			var r2 := pick_receiver(p, dir, pw, "through")
			return acts.pass_ball(p, r2, _through_target(p, r2, dir, pw), "through", pw)
		"lob":
			if _crossing_position(p):
				return acts.pass_ball(p, null, _cross_target(p, dir), "cross", pw)
			var r3 := pick_receiver(p, dir, pw, "lob")
			var tgt: Vector3
			if r3 != null:
				tgt = KickSolver.lead_target(ball.position, r3.position, r3.vel, 6.0, 0.9)[0]
			else:
				tgt = Pitch.clamp_to_pitch(p.position + dir * lerpf(15.0, 50.0, pw), -2.0)
			return acts.pass_ball(p, r3, tgt, "lob", pw)
		"shoot":
			return acts.shoot(p, shot_target(p, dir, pw), pw, false)
	return false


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
		if kind == "shoot":
			ok = m.actions.header(p, "shot", shot_target(p, dir, 0.8), pw)
		else:
			var r := pick_receiver(p, dir, pw, "pass")
			var tgt: Vector3 = r.position if r != null else p.position + dir * 12.0
			ok = m.actions.header(p, "pass", tgt, pw)
		if ok:
			queued = {}
		return
	if m.actions.can_kick(p):
		if _do(kind, pw, dir):
			queued = {}


# =====================================================================
# targeting
# =====================================================================

func pick_receiver(p: Footballer, dir: Vector3, pw: float, kind: String) -> Footballer:
	var best: Footballer = null
	var best_s := -INF
	var pref := lerpf(10.0, 38.0, pw) if kind != "lob" else lerpf(18.0, 55.0, pw)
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


func _through_target(p: Footballer, r, dir: Vector3, pw: float) -> Vector3:
	var ball: Ball = m.ball
	if r == null:
		return Pitch.clamp_to_pitch(p.position + dir * lerpf(12.0, 35.0, pw), -2.0)
	var run_dir: Vector3 = r.vel.normalized() if r.speed() > 2.0 else Vector3(float(team.attack_dir), 0.0, 0.0)
	var dirb := (run_dir * 0.6 + dir * 0.4).normalized()
	var lt := KickSolver.lead_target(ball.position, r.position, r.vel, 4.5, 1.1)
	return Pitch.clamp_to_pitch(lt[0] + dirb * lerpf(2.0, 10.0, pw), -2.0)


func _crossing_position(p: Footballer) -> bool:
	var f := team.to_team(p.position)
	return f.x > 0.55 and absf(f.y) > 0.33


func _cross_target(p: Footballer, dir: Vector3) -> Vector3:
	var goal := team.opp_goal()
	var sx := signf(goal.x)
	# the attacker in the box best aligned with the stick, else the penalty spot area
	var best = null
	var bs := -INF
	for q in team.players:
		if q == p or not Pitch.in_penalty_area(q.position, int(sx), 3.0):
			continue
		var to := _flat(q.position - p.position)
		var s := -absf(dir.signed_angle_to(to, Vector3.UP)) if move_mag > 0.2 else -absf(q.position.z) * 0.1
		if s > bs:
			bs = s
			best = q
	if best != null:
		return Vector3(best.position.x + best.vel.x * 0.8, 0.0, best.position.z + best.vel.z * 0.8)
	return Vector3(goal.x - sx * 10.0, 0.0, 0.0)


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


func _punt_target(p: Footballer, dir: Vector3, pw: float) -> Vector3:
	var d := dir if dir.dot(Vector3(float(team.attack_dir), 0.0, 0.0)) > 0.2 else Vector3(float(team.attack_dir), 0.0, 0.0)
	return Pitch.clamp_to_pitch(p.position + d * lerpf(30.0, 58.0, pw), -4.0)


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
			var r := pick_receiver(p, dir, pw, "pass")
			var tgt: Vector3 = r.position if r != null else Pitch.clamp_to_pitch(p.position + dir * lerpf(8.0, 24.0, pw), -2.0)
			ok = acts.pass_ball(p, r, tgt, "throw_in", pw)
		"penalty":
			ok = acts.shoot(p, shot_target(p, dir, pw), pw, false)
		"free_kick":
			if kind == "shoot":
				ok = acts.shoot(p, shot_target(p, dir, pw), pw, true)
			else:
				ok = _do(kind, pw, dir)
		"corner":
			if kind in ["lob", "shoot"]:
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


func on_ball_played(p: Footballer, kind: String, receiver) -> void:
	if p.team != team.index:
		return
	if receiver != null and is_instance_valid(receiver) and kind != "shot" and kind != "header_shot":
		switch_to(receiver, true)
		switch_cd = 0.8
