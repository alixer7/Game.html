class_name KeeperAI
extends RefCounted
## Goalkeeper brain: positioning on the ball/goal bisector with a line depth that
## depends on the danger, sweeping behind the defence, rushing out in one-on-ones,
## shot reading with a skill-based reaction time and timed save animations (catch,
## parry, diving saves), claiming loose balls and crosses in the box, penalties and
## distribution (throw, punt, short pass).

var m
var _react := {}       # keeper -> time since the current shot was first seen
var _react_need := {}  # keeper -> reaction time for the current shot
var _hold := {}        # keeper -> time in possession
var _pen_guess := {}   # keeper -> {side, correct}
var _charge := {}      # keeper -> time until which he rushes out (called by the human)


func _init(p_match) -> void:
	m = p_match


static func _flat(v: Vector3) -> Vector3:
	return Vector3(v.x, 0.0, v.z)


func tick(k: Footballer, team: Team, dt: float) -> void:
	var ball: Ball = m.ball
	if ball.owner_player == k:
		_with_ball(k, team, dt)
		return
	_hold.erase(k)
	if m.phase != Match.Phase.PLAYING:
		_react.erase(k)
		if m.phase == Match.Phase.SET_PIECE and m.set_piece.taker == k:
			return
		m.set_piece_steer(k)
		return
	if k.state != Footballer.State.MOVE:
		return
	var threat := shot_threat(team)
	if not threat.is_empty():
		if not _react.has(k):
			_react[k] = 0.0
			_react_need[k] = maxf(0.06, 0.3 - 0.18 * k.keeping + randf_range(-0.03, 0.04))
		_react[k] = float(_react[k]) + dt
		if float(_react[k]) >= float(_react_need[k]):
			if _try_save(k, team, threat):
				return
		# set: small adjustment towards the shot line, facing the ball
		var cross: Vector3 = threat["point"]
		var line_pt := Vector3(k.position.x, 0.0, clampf(cross.z, -Pitch.GOAL_HALF_WIDTH, Pitch.GOAL_HALF_WIDTH))
		var to := _flat(line_pt - k.position)
		if to.length() > 0.2 and float(_react[k]) >= float(_react_need[k]):
			k.set_strafe(to, minf(4.0, to.length() * 4.0), _flat(ball.position - k.position))
		else:
			k.stop_move()
			k.face_towards(ball.position)
		return
	_react.erase(k)
	var ai = m.team_ai[team.index]
	if ai.chaser == k and ball.owner_player == null and not ball.held:
		_come_for_ball(k, team, ai.chase_point)
		return
	if _charging(k, team):
		return
	_position(k, team)


## the human called the keeper out (flick PRESS down): he rushes at the ball
## carrier to close the angle / smother it, for a couple of seconds
func charge(k: Footballer) -> void:
	if k != null:
		_charge[k] = m.ball.sim_time + 2.5


func _charging(k: Footballer, team: Team) -> bool:
	if float(_charge.get(k, -1.0)) < m.ball.sim_time:
		return false
	var ball: Ball = m.ball
	var carrier = ball.owner_player
	if carrier == null or carrier.team == k.team:
		_charge.erase(k)
		return false
	var tgt: Vector3 = carrier.position + carrier.vel * 0.35
	var to := _flat(tgt - k.position)
	k.set_move(to, k.top_speed(true), true)
	if to.length() < 1.8 and k.can_act():
		# go down at the attacker's feet (hands only inside the area)
		m.actions.tackle(k, true)
		_charge.erase(k)
	return true


## predicted crossing of our goal line inside (or near) the goal mouth
func shot_threat(team: Team) -> Dictionary:
	var ball: Ball = m.ball
	if ball.owner_player != null or ball.held:
		return {}
	var side := -team.attack_dir
	var gx := Pitch.HALF_LENGTH * side
	if ball.vel.x * side < 3.0:
		return {}
	if absf(ball.position.x - gx) > 45.0:
		return {}
	var path: PackedVector3Array = m.ball_path(2.0)
	for i in path.size():
		var pt := path[i]
		if (pt.x - gx) * side >= 0.0:
			if absf(pt.z) < Pitch.GOAL_HALF_WIDTH + 0.8 and pt.y < Pitch.GOAL_HEIGHT + 0.5:
				return {"t": i * Match.PATH_DT, "point": pt}
			return {}
	return {}


func _try_save(k: Footballer, team: Team, threat: Dictionary) -> bool:
	var t_cross: float = threat["t"]
	var reach := 0.4 + 0.65 * k.keeping
	var plan: Dictionary = m.actions.plan_contact(k, ["deflect"], {"max_t": t_cross + 0.02, "max_warp": reach, "h_tol": 0.5, "exclude": []})
	if plan.is_empty():
		return false
	if not m.actions.keeper_may_handle(k, plan["point"]):
		return false  # outside his area: no diving with the hands (he can still block it with his body)
	var clip: AnimLib.Clip = plan["clip"]
	k.play_action(clip, {"warp_to": plan["point"], "yaw_extra": plan["yaw"], "max_warp": reach + 0.2, "kind": "save", "blend": 0.05,
		"on_contact": func(kk): _save_contact(kk, clip)})
	m.match_event.emit("dive", {"player": k})
	return true


func _save_contact(k: Footballer, clip: AnimLib.Clip) -> void:
	var ball: Ball = m.ball
	if ball.owner_player != null or ball.held:
		return
	var cw := k.contact_world()
	var d := ball.position.distance_to(cw)
	var hand_r := 0.36 + 0.32 * k.keeping
	if d > hand_r:
		return
	if not m.actions.keeper_may_handle(k):
		# the ball has left his area: it may only come off his body
		m.actions.body_block(k)
		return
	var spd := ball.vel.length()
	# getting a hand to it is not the same as keeping it out: a well struck shot
	# at full stretch often beats the keeper anyway (or only gets fingertips)
	var ease := 1.0 - d / hand_r
	var stretch := clampf((_flat(cw - k.act_origin).length() - 1.0) / 1.6, 0.0, 1.0)
	var p_save := clampf(0.62 + 0.4 * ease + 0.3 * (k.keeping - 0.5) - maxf(0.0, spd - 20.0) * 0.02 - stretch * 0.2, 0.12, 0.97)
	if randf() > p_save:
		if randf() < 0.35:
			# fingertips: slows it and changes its path a little
			var v := ball.vel * randf_range(0.6, 0.85)
			v = v.rotated(Vector3.UP, randf_range(-0.25, 0.25))
			v.y += randf_range(0.0, 2.0)
			ball.kick(v, ball.spin * 0.3, k)
			m.actions.block_claim(k, 0.5)
			m.on_ball_touched(k, false, "fingertips")
		return
	var holdable := String(clip.name).find("holdball") >= 0
	var catch_ok := holdable and spd < 9.0 + 15.0 * k.keeping and randf() < 0.4 + 0.55 * k.keeping
	m.stats[k.team]["saves"] += 1
	if catch_ok:
		m.actions.keeper_catch(k)
	else:
		m.actions.parry(k, ball.position)
	m.match_event.emit("save", {"player": k, "catch": catch_ok})


func _come_for_ball(k: Footballer, team: Team, point: Vector3) -> void:
	var ball: Ball = m.ball
	var d := _flat(ball.position - k.position).length()
	if d < 4.5 and ball.ground_speed() > 1.5:
		var plan: Dictionary = m.actions.plan_contact(k, ["deflect"], {"max_t": 0.5, "max_warp": 0.9, "h_tol": 0.4, "include": ["holdball"]})
		# gathering it in the hands only inside his area; outside it he uses his feet
		if not plan.is_empty() and m.actions.keeper_may_handle(k, plan["point"]):
			var clip: AnimLib.Clip = plan["clip"]
			k.play_action(clip, {"warp_to": plan["point"], "yaw_extra": plan["yaw"], "max_warp": 1.0, "kind": "save", "blend": 0.06,
				"on_contact": func(kk): _save_contact(kk, clip)})
			return
	var to := _flat(point - k.position)
	k.set_move(to, k.top_speed(true), to.length() > 3.0)


func _position(k: Footballer, team: Team) -> void:
	var ball: Ball = m.ball
	var side := -team.attack_dir
	var gx := Pitch.HALF_LENGTH * side
	var goal := Vector3(gx, 0.0, 0.0)
	var bp := ball.position + _flat(ball.vel) * 0.25
	var to_ball := _flat(bp - goal)
	var dist := to_ball.length()
	var dir := to_ball / maxf(dist, 0.01)
	var depth: float
	if dist > 50.0:
		depth = 13.0
	elif dist > 28.0:
		depth = lerpf(4.5, 13.0, (dist - 28.0) / 22.0)
	else:
		depth = lerpf(1.2, 4.5, dist / 28.0)
	var carrier = ball.owner_player
	if carrier != null and carrier.team != k.team and dist < 22.0 and _clear_run(carrier, team):
		depth = clampf((dist - 3.0) * (0.45 + 0.35 * k.keeping), 1.0, 9.0)
	var target := goal + dir * depth
	var lim := Pitch.GOAL_HALF_WIDTH * (1.2 if dist < 30.0 else 3.0)
	target.z = clampf(target.z, -lim, lim)
	if (target.x - gx) * side > -0.5:
		target.x = gx - side * 0.5
	var to := _flat(target - k.position)
	var d := to.length()
	var face := _flat(ball.position - k.position)
	if d < 0.3:
		k.stop_move()
		k.face_towards(ball.position)
	elif d < 5.0:
		k.set_strafe(to, clampf(d * 2.2, 0.8, 4.2), face)
	else:
		k.set_move(to, k.top_speed(d > 9.0), d > 9.0)


## attacker with the ball and no outfield defender between him and the goal
func _clear_run(carrier: Footballer, team: Team) -> bool:
	var side := -team.attack_dir
	var gx := Pitch.HALF_LENGTH * side
	var cdist := absf(gx - carrier.position.x)
	for q in team.players:
		if q.keeper:
			continue
		var qd := absf(gx - q.position.x)
		if qd < cdist and absf(q.position.z - carrier.position.z) < 7.0:
			return false
	return true


func _with_ball(k: Footballer, team: Team, dt: float) -> void:
	var ball: Ball = m.ball
	if k.controlled or m.phase != Match.Phase.PLAYING:
		return
	_hold[k] = float(_hold.get(k, 0.0)) + dt
	var t: float = _hold[k]
	if not k.can_act():
		return
	if ball.held:
		if t < 1.3:
			k.stop_move()
			k.face_towards(team.opp_goal())
			return
		_distribute(k, team, true)
	else:
		if t < 0.5:
			k.stop_move()
			return
		_distribute(k, team, false)


func _distribute(k: Footballer, team: Team, hands: bool) -> void:
	var best = null
	var best_s := -INF
	var ai = m.team_ai[team.index]
	for q in team.players:
		if q == k:
			continue
		var d: float = q.position.distance_to(k.position)
		if d < 8.0 or d > 38.0:
			continue
		var free := INF
		for o in team.opponent.players:
			free = minf(free, o.position.distance_to(q.position))
		var lane: float = ai._lane_clearance(k.position, q.position)
		var s := minf(free, 10.0) * 0.4 + minf(lane, 5.0) * 0.6 - d * 0.03
		if s > best_s:
			best_s = s
			best = q
	var ok := false
	if best != null and best_s > 4.0 and randf() < 0.8:
		ok = m.actions.pass_ball(k, best, best.position, "throw" if hands else "pass", 0.55)
	else:
		var target := team.to_world(Vector2(randf_range(0.0, 0.35), randf_range(-0.55, 0.55)))
		ok = m.actions.pass_ball(k, null, target, "punt" if hands else "clear", 1.0)
	if ok:
		_hold[k] = -2.0


## penalty: the keeper commits to a side as the ball is struck
func penalty_kicked(k: Footballer, team: Team) -> void:
	if k == null or k.state != Footballer.State.MOVE:
		return
	var threat := shot_threat(team)
	var actual := 0
	if not threat.is_empty():
		var z: float = threat["point"].z
		actual = 0 if absf(z) < 1.0 else int(signf(z))
	var guess: int = [-1, 0, 1][randi() % 3]
	if randf() < 0.2 + 0.3 * k.keeping:
		guess = actual
	if guess == actual:
		_react[k] = 10.0
		_react_need[k] = 0.0
		if not threat.is_empty() and _try_save(k, team, threat):
			return
	if guess == 0:
		return
	# dive to the guessed side: local +x is the keeper's left
	var world_dir := Vector3(0.0, 0.0, float(guess))
	var want_left := k.to_local_dir(world_dir).x > 0.0
	var best: AnimLib.Clip = null
	for c: AnimLib.Clip in AnimLib.clips_of("deflect"):
		var nm := String(c.name)
		if nm.find("idle_090") < 0 or nm.find("deflect_far") < 0:
			continue
		if (c.contact_pos.x > 0.0) == want_left:
			best = c
			break
	if best != null:
		k.play_action(best, {"kind": "save", "blend": 0.05, "on_contact": func(kk): _save_contact(kk, best)})
		m.match_event.emit("dive", {"player": k})
