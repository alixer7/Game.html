class_name SetPiece
extends RefCounted
## Restarts: kick-off, throw-in, corner, goal kick, free kick (direct / indirect, with
## a defensive wall when it is in shooting range) and penalty. Places the ball and the
## players, chooses the taker, keeps opponents at the legal distance and lets the AI
## (or the human, when the taker is his) take it.

var m
var kind := ""
var team_idx := 0
var spot := Vector3.ZERO
var taker: Footballer = null
var partner = null
var targets := {}          # Footballer -> Vector3
var looks := {}            # Footballer -> Vector3 (point to face)
var wall: Array = []
var indirect := false
var wait := 1.2
var t := 0.0
var taken := false
var run_up := Callable()      # kick to perform once the taker has stepped up to the ball
var run_up_until := 0.0
var aim := Vector3.ZERO    # default aim point (human hint / camera)


func _init(p_match) -> void:
	m = p_match


static func _flat(v: Vector3) -> Vector3:
	return Vector3(v.x, 0.0, v.z)


func setup(r: Dictionary) -> void:
	kind = r["type"]
	team_idx = r["team"]
	spot = r["pos"]
	indirect = r.get("indirect", false)
	targets.clear()
	looks.clear()
	wall.clear()
	partner = null
	taker = null
	taken = false
	t = 0.0
	var att: Team = m.teams[team_idx]
	var dfd: Team = att.opponent
	var ball: Ball = m.ball
	if ball.owner_player != null:
		ball.owner_player.release_ball()
	ball.owner_player = null
	ball.held = false
	match kind:
		"kickoff":
			_kickoff(att, dfd)
		"throw_in":
			_throw_in(att, dfd)
		"corner":
			_corner(att, dfd)
		"goal_kick":
			_goal_kick(att, dfd)
		"free_kick":
			_free_kick(att, dfd)
		"penalty":
			_penalty(att, dfd)
	_enforce_distances(dfd)
	for p in m.players:
		var tp: Vector3 = targets.get(p, p.position)
		tp = Vector3(clampf(tp.x, -Pitch.HALF_LENGTH - 3.0, Pitch.HALF_LENGTH + 3.0), 0.0, clampf(tp.z, -Pitch.HALF_WIDTH - 3.0, Pitch.HALF_WIDTH + 3.0))
		var look: Vector3 = looks.get(p, spot)
		var d := look - tp
		p.teleport(tp, atan2(d.x, d.z) if d.length() > 0.01 else p.facing)
	ball.place(Vector3(spot.x, Ball.RADIUS, spot.z))
	if kind == "throw_in" and taker != null:
		ball.held = true
		ball.owner_player = taker
		var hold := AnimLib.clip(&"gf_pass_idle_special_000_throw")
		if hold:
			taker.play_action(hold, {"speed": 0.0, "kind": "hold", "blend": 0.2})
		ball.position = m.held_ball_point(taker)
		ball.reset_physics_interpolation()
	ball.last_touch = null
	ball.last_touch_team = -1
	wait = {"kickoff": 1.4, "throw_in": 1.0, "corner": 1.6, "goal_kick": 1.4, "free_kick": 1.8, "penalty": 2.2}.get(kind, 1.2) + randf_range(0.0, 0.5)
	var goal := att.opp_goal()
	aim = goal if kind in ["penalty", "free_kick"] else spot + Vector3(att.attack_dir * 10.0, 0.0, 0.0)


func is_human_taker() -> bool:
	return taker != null and m.human != null and m.human.team.index == team_idx and m.human.player == taker


# =====================================================================
# layouts
# =====================================================================

func _shape_all(tm: Team, ball_pos: Vector3, attacking: bool) -> void:
	var bt := tm.to_team(ball_pos)
	for p in tm.players:
		targets[p] = tm.shape_target(p.slot, bt, attacking)
		looks[p] = ball_pos


func _outfield(tm: Team) -> Array:
	var out: Array = []
	for p in tm.players:
		if not p.keeper:
			out.append(p)
	return out


func _nearest(list: Array, pos: Vector3, exclude: Array = []) -> Footballer:
	var best: Footballer = null
	var bd := INF
	for p in list:
		if p in exclude:
			continue
		var d: float = p.position.distance_to(pos)
		if d < bd:
			bd = d
			best = p
	return best


func _kickoff(att: Team, dfd: Team) -> void:
	spot = Vector3.ZERO
	for tm in [att, dfd]:
		for p in tm.players:
			var s: Array = tm.shape[p.slot]
			var fx: float = s[1]
			var fy: float = s[2]
			var pos: Vector3
			if p.keeper:
				pos = tm.to_world(Vector2(-0.955, 0.0))
			else:
				var kx := -0.04 - (0.04 - fx) * 0.62
				pos = tm.to_world(Vector2(clampf(kx, -0.8, -0.03), fy * 0.92))
			targets[p] = pos
			looks[p] = Vector3(tm.attack_dir * 20.0, 0.0, pos.z * 0.3)
	# the two most advanced players take it
	var fw := _outfield(att)
	fw.sort_custom(func(a, b): return float(att.shape[a.slot][1]) > float(att.shape[b.slot][1]))
	taker = fw[0]
	partner = fw[1] if fw.size() > 1 else null
	targets[taker] = Vector3(-att.attack_dir * 0.5, 0.0, 0.2)
	looks[taker] = Vector3(att.attack_dir * 5.0, 0.0, 0.0)
	if partner != null:
		targets[partner] = Vector3(-att.attack_dir * 0.8, 0.0, -2.6 if randf() < 0.5 else 2.6)
		looks[partner] = Vector3.ZERO
	for p in dfd.players:
		var pos2: Vector3 = targets[p]
		var r := Vector2(pos2.x, pos2.z).length()
		if r < Pitch.CENTER_CIRCLE_RADIUS + 0.6:
			var dirv := Vector2(pos2.x, pos2.z)
			if dirv.length() < 0.1:
				dirv = Vector2(-dfd.attack_dir, 0.0)
			dirv = dirv.normalized() * (Pitch.CENTER_CIRCLE_RADIUS + 0.8)
			targets[p] = Vector3(dirv.x, 0.0, dirv.y)


func _throw_in(att: Team, dfd: Team) -> void:
	var sz := signf(spot.z) if absf(spot.z) > 0.01 else 1.0
	spot = Vector3(clampf(spot.x, -Pitch.HALF_LENGTH + 1.5, Pitch.HALF_LENGTH - 1.5), 0.0, sz * Pitch.HALF_WIDTH)
	_shape_all(att, spot, true)
	_shape_all(dfd, spot, false)
	var outs := _outfield(att)
	var cand: Array = []
	for p in outs:
		if p.role in ["RB", "LB", "RWB", "LWB", "RM", "LM", "RW", "LW"]:
			cand.append(p)
	var near_any := _nearest(outs, spot)
	taker = _nearest(cand, spot) if cand.size() > 0 else near_any
	if taker.position.distance_to(spot) > near_any.position.distance_to(spot) + 12.0:
		taker = near_any
	targets[taker] = Vector3(spot.x, 0.0, sz * (Pitch.HALF_WIDTH + 0.45))
	looks[taker] = Vector3(spot.x + att.attack_dir * 3.0, 0.0, sz * (Pitch.HALF_WIDTH - 10.0))
	# two short options
	var o1 := _nearest(outs, spot, [taker])
	var o2 := _nearest(outs, spot, [taker, o1])
	var a := float(att.attack_dir)
	if o1 != null:
		targets[o1] = Pitch.clamp_to_pitch(spot + Vector3(a * randf_range(5.0, 9.0), 0.0, -sz * randf_range(3.0, 6.0)), -1.0)
	if o2 != null:
		targets[o2] = Pitch.clamp_to_pitch(spot + Vector3(-a * randf_range(4.0, 7.0), 0.0, -sz * randf_range(7.0, 11.0)), -1.0)
	# their markers
	var defs := _outfield(dfd)
	for o in [o1, o2]:
		if o == null:
			continue
		var mk := _nearest(defs, targets[o])
		if mk != null:
			defs.erase(mk)
			var own_goal := dfd.own_goal()
			targets[mk] = targets[o] + (own_goal - targets[o]).normalized() * 1.4


func _corner(att: Team, dfd: Team) -> void:
	var sx := signf(spot.x) if absf(spot.x) > 0.01 else float(att.attack_dir)
	var sz := signf(spot.z) if absf(spot.z) > 0.01 else 1.0
	spot = Vector3(sx * (Pitch.HALF_LENGTH - 0.35), 0.0, sz * (Pitch.HALF_WIDTH - 0.35))
	var gx := sx * Pitch.HALF_LENGTH
	var outs := _outfield(att)
	# taker: best passer among wide / attacking players
	var best_t: Footballer = null
	var bs := -INF
	for p in outs:
		var s: float = p.passing + (0.08 if p.role in ["RW", "LW", "RM", "LM", "CAM", "CM"] else 0.0) - (0.2 if p.role == "CB" else 0.0)
		if s > bs:
			bs = s
			best_t = p
	taker = best_t
	targets[taker] = spot + Vector3(sx * 0.9, 0.0, sz * 0.9)
	looks[taker] = Vector3(gx - sx * 11.0, 0.0, 0.0)
	var box := [
		Vector3(gx - sx * 5.0, 0.0, sz * 2.2), Vector3(gx - sx * 11.0, 0.0, -sz * 1.0), Vector3(gx - sx * 6.5, 0.0, -sz * 3.8),
		Vector3(gx - sx * 8.0, 0.0, sz * 0.5), Vector3(gx - sx * 15.5, 0.0, sz * 3.0), Vector3(gx - sx * 17.0, 0.0, -sz * 8.0)]
	# headers: central defenders and strikers first
	var runners: Array = []
	for role_pref in [["CB"], ["ST", "CF"], ["CDM", "CM", "CAM"], ["RW", "LW", "RM", "LM"]]:
		for p in outs:
			if p != taker and p.role in role_pref and runners.size() < 6:
				runners.append(p)
	var rest: Array = []
	for p in outs:
		if p != taker and not (p in runners):
			rest.append(p)
	for i in runners.size():
		targets[runners[i]] = box[i] + Vector3(randf_range(-0.7, 0.7), 0.0, randf_range(-0.7, 0.7))
		looks[runners[i]] = spot
	for i in rest.size():
		targets[rest[i]] = att.to_world(Vector2(0.05 + 0.18 * i, -0.3 + 0.6 * float(i % 2)))
		looks[rest[i]] = spot
	targets[att.keeper()] = att.to_world(Vector2(-0.85, 0.0))
	looks[att.keeper()] = spot
	# defending side
	var k := dfd.keeper()
	targets[k] = Vector3(gx - sx * 0.6, 0.0, sz * 0.6)
	looks[k] = spot
	var defs := _outfield(dfd)
	var post_guard := _nearest(defs, Vector3(gx, 0.0, sz * 3.5))
	defs.erase(post_guard)
	targets[post_guard] = Vector3(gx - sx * 0.7, 0.0, sz * (Pitch.GOAL_HALF_WIDTH - 0.3))
	looks[post_guard] = spot
	var goal := Vector3(gx, 0.0, 0.0)
	for r in runners:
		var mk := _nearest(defs, targets[r])
		if mk == null:
			break
		defs.erase(mk)
		targets[mk] = targets[r] + (goal - targets[r]).normalized() * 1.0 + Vector3(0.0, 0.0, randf_range(-0.4, 0.4))
		looks[mk] = spot
	# remaining defenders: zonal at the six-yard line, the most advanced stay up
	defs.sort_custom(func(a, b): return dfd.shape[a.slot][1] > dfd.shape[b.slot][1])
	for i in defs.size():
		var p: Footballer = defs[i]
		if i == 0:
			targets[p] = dfd.to_world(Vector2(-0.04, 0.1))
		else:
			targets[p] = Vector3(gx - sx * (6.0 + 3.0 * (i % 2)), 0.0, randf_range(-6.0, 6.0))
		looks[p] = spot


func _goal_kick(att: Team, dfd: Team) -> void:
	var side := -att.attack_dir
	var gx := Pitch.HALF_LENGTH * side
	var sz := signf(spot.z) if absf(spot.z) > 0.5 else (1.0 if randf() < 0.5 else -1.0)
	spot = Vector3(gx - side * 5.0, 0.0, sz * 4.5)
	var bt := Vector2(-0.82, -sz * float(att.attack_dir) * 0.15)
	for p in att.players:
		targets[p] = att.shape_target(p.slot, bt, true)
		looks[p] = spot
		if p.role == "CB":
			var s: Array = att.shape[p.slot]
			targets[p] = att.to_world(Vector2(-0.7, signf(float(s[2]) + 0.001) * 0.5))
	taker = att.keeper()
	targets[taker] = spot + Vector3(side * 1.4, 0.0, 0.0)
	looks[taker] = spot + Vector3(-side * 10.0, 0.0, 0.0)
	_shape_all(dfd, spot, false)
	# opponents outside the penalty area until the ball is in play
	for p in dfd.players:
		var tp: Vector3 = targets[p]
		if Pitch.in_penalty_area(tp, side, 1.0):
			tp.x = gx - side * (Pitch.PENALTY_AREA_DEPTH + 1.5)
			targets[p] = tp


func _free_kick(att: Team, dfd: Team) -> void:
	spot = Pitch.clamp_to_pitch(spot, -0.4)
	var goal := att.opp_goal()
	var to_goal := _flat(goal - spot)
	var dist_goal := to_goal.length()
	var dangerous := dist_goal < 33.0 and absf(spot.z) < 27.0
	_shape_all(att, spot, true)
	_shape_all(dfd, spot, false)
	var outs := _outfield(att)
	if dangerous and not indirect:
		var bt: Footballer = null
		var bs := -INF
		for p in outs:
			var s: float = p.shooting * 0.6 + p.passing * 0.4
			if s > bs:
				bs = s
				bt = p
		taker = bt
	else:
		taker = _nearest(outs, spot)
	var aim_dir := to_goal.normalized() if dangerous else Vector3(float(att.attack_dir), 0.0, 0.0)
	targets[taker] = spot - aim_dir * 1.4 + Vector3(aim_dir.z, 0.0, -aim_dir.x) * 0.5
	looks[taker] = spot + aim_dir * 5.0
	if not dangerous:
		return
	# defensive wall towards the near post
	var near_post := Vector3(goal.x, 0.0, signf(spot.z + 0.001) * Pitch.GOAL_HALF_WIDTH * 0.55)
	var wdir := _flat(near_post - spot).normalized()
	var perp := Vector3(wdir.z, 0.0, -wdir.x)
	var n := 2
	if dist_goal < 28.0:
		n = 3
	if dist_goal < 24.0 and absf(spot.z) < 14.0:
		n = 4
	if dist_goal < 21.0 and absf(spot.z) < 9.0:
		n = 5
	var wall_c := spot + wdir * (Pitch.CENTER_CIRCLE_RADIUS + 0.05)
	var defs := _outfield(dfd)
	defs.sort_custom(func(a, b): return a.position.distance_to(wall_c) < b.position.distance_to(wall_c))
	for i in mini(n, defs.size()):
		var p: Footballer = defs[i]
		wall.append(p)
		targets[p] = wall_c + perp * ((float(i) - float(n - 1) * 0.5) * 0.62)
		looks[p] = spot
	# attackers in the box, defenders marking them
	var box_pts := [Vector3(0, 0, 3), Vector3(0, 0, -2), Vector3(0, 0, -7), Vector3(0, 0, 7)]
	var gx := goal.x
	var sx := signf(gx)
	var attackers: Array = []
	for p in outs:
		if p != taker and p.role in ["ST", "CB", "CF", "CAM", "LW", "RW", "CM"] and attackers.size() < 4:
			attackers.append(p)
	for i in attackers.size():
		var bp: Vector3 = box_pts[i]
		targets[attackers[i]] = Vector3(gx - sx * randf_range(9.0, 14.0), 0.0, bp.z)
		looks[attackers[i]] = spot
	var markers: Array = []
	for p in _outfield(dfd):
		if not (p in wall):
			markers.append(p)
	for a in attackers:
		var mk := _nearest(markers, targets[a])
		if mk == null:
			break
		markers.erase(mk)
		targets[mk] = targets[a] + (goal - targets[a]).normalized() * 1.0
	var k := dfd.keeper()
	targets[k] = Vector3(gx - sx * 0.8, 0.0, -signf(spot.z + 0.001) * 0.9)
	looks[k] = spot


func _penalty(att: Team, dfd: Team) -> void:
	var side := att.attack_dir
	spot = Pitch.penalty_spot(side)
	var best: Footballer = null
	var bs := -INF
	for p in _outfield(att):
		if p.shooting > bs:
			bs = p.shooting
			best = p
	taker = best
	targets[taker] = spot - Vector3(float(side) * 2.2, 0.0, 0.5)
	looks[taker] = Vector3(Pitch.HALF_LENGTH * side, 0.0, 0.0)
	var k := dfd.keeper()
	targets[k] = Vector3((Pitch.HALF_LENGTH - 0.15) * side, 0.0, 0.0)
	looks[k] = spot
	var others: Array = []
	for p in m.players:
		if p != taker and p != k:
			others.append(p)
	var x_line := (Pitch.HALF_LENGTH - Pitch.PENALTY_AREA_DEPTH - 3.5) * side
	for i in others.size():
		var p: Footballer = others[i]
		var z := -17.0 + 34.0 * float(i) / maxf(1.0, float(others.size() - 1))
		targets[p] = Vector3(x_line - side * randf_range(0.0, 3.0), 0.0, z + randf_range(-0.6, 0.6))
		looks[p] = spot


func _enforce_distances(dfd: Team) -> void:
	var min_d := 9.15
	if kind == "throw_in":
		min_d = 2.5
	elif kind == "kickoff" or kind == "penalty" or kind == "goal_kick":
		return
	for p in dfd.players:
		if p in wall:
			continue
		if kind == "corner" and p.keeper:
			continue
		var tp: Vector3 = targets.get(p, p.position)
		var d := _flat(tp - spot)
		if d.length() < min_d:
			var dirv := d.normalized() if d.length() > 0.05 else _flat(dfd.own_goal() - spot).normalized()
			tp = spot + dirv * (min_d + 0.3)
			targets[p] = Pitch.clamp_to_pitch(tp, 1.0)


# =====================================================================
# steering during stoppages
# =====================================================================

func steer(p: Footballer) -> void:
	var ball: Ball = m.ball
	if m.phase == Match.Phase.SET_PIECE:
		if p == taker:
			if run_up.is_valid() and not ball.held:
				# step up to the ball
				var to := _flat(ball.position - p.position)
				p.set_move(to, clampf(to.length() * 1.8, 1.4, 4.2), false)
			else:
				p.stop_move()
			return
		var tgt: Vector3 = targets.get(p, p.position)
		var d := _flat(tgt - p.position)
		if d.length() > 0.5:
			p.set_move(d, minf(d.length() * 1.5, 3.5), false)
		else:
			p.stop_move()
			p.face_towards(ball.position)
		return
	if m.phase == Match.Phase.GOAL:
		m.goal_steer(p)
		return
	var tm: Team = m.teams[p.team]
	var spt := tm.shape_target(p.slot, tm.to_team(ball.position), false)
	if p.keeper:
		spt = tm.to_world(Vector2(-0.94, 0.0))
	var d2 := _flat(spt - p.position)
	if m.phase == Match.Phase.STOPPED and d2.length() > 4.0:
		p.set_move(d2, 1.7, false)
	else:
		p.stop_move()
		p.face_towards(ball.position)


# =====================================================================
# taking it (AI)
# =====================================================================

func tick(dt: float) -> void:
	t += dt
	if taker == null or not is_instance_valid(taker) or taker.sent_off:
		_pick_new_taker()
		return
	if run_up.is_valid():
		if taker_at_ball() and taker.can_act():
			var fn := run_up
			run_up = Callable()
			if fn.call():
				taken = true
				wait = t
		elif t > run_up_until:
			run_up = Callable()
			taken = false
			wait = t + 0.3
		return
	if taken:
		# kick attempt that never touched the ball: try again
		if taker.state == Footballer.State.MOVE and t > wait + 0.8:
			taken = false
			wait = t + 0.4
		return
	if is_human_taker():
		return
	if t < wait or not taker.can_act():
		return
	if not taker_at_ball():
		request_take(_ai_take)
		return
	if _ai_take():
		taken = true
	else:
		wait = t + 0.4


## true when the taker is close enough to play the ball (or holds it for a throw)
func taker_at_ball() -> bool:
	var ball: Ball = m.ball
	if ball.held:
		return ball.owner_player == taker
	return _flat(ball.position - taker.position).length() < 1.45


## performs `fn` (returns bool) now, or after the taker has stepped up to the ball
func request_take(fn: Callable) -> bool:
	if taker_at_ball():
		return fn.call()
	run_up = fn
	run_up_until = t + 4.0
	taken = true
	return true


func _pick_new_taker() -> void:
	var att: Team = m.teams[team_idx]
	taker = _nearest(_outfield(att), spot)


func _ai_take() -> bool:
	var att: Team = m.teams[team_idx]
	var acts = m.actions
	var a := float(att.attack_dir)
	match kind:
		"kickoff":
			var r = partner
			if r == null:
				r = _nearest(_outfield(att), spot, [taker])
			return acts.pass_ball(taker, r, r.position, "pass", 0.3)
		"throw_in":
			var r2 := _best_option(att, 24.0, 4.0)
			if r2 != null:
				return acts.pass_ball(taker, r2, r2.position, "throw_in", 0.5)
			var tgt := Pitch.clamp_to_pitch(spot + Vector3(a * 14.0, 0.0, -signf(spot.z) * 5.0), -2.0)
			return acts.pass_ball(taker, null, tgt, "throw_in", 0.7)
		"corner":
			var short := _best_option(att, 14.0, 5.0)
			if short != null and randf() < 0.18:
				return acts.pass_ball(taker, short, short.position, "pass", 0.4)
			var gx := signf(spot.x) * Pitch.HALF_LENGTH
			var zones := [Vector3(gx - signf(gx) * 5.5, 0.0, signf(spot.z) * 2.5), Vector3(gx - signf(gx) * 10.5, 0.0, 0.0), Vector3(gx - signf(gx) * 7.0, 0.0, -signf(spot.z) * 3.5)]
			var tz: Vector3 = zones[randi() % zones.size()]
			tz += Vector3(randf_range(-1.0, 1.0), 0.0, randf_range(-1.2, 1.2))
			return acts.pass_ball(taker, null, tz, "cross", 0.8)
		"goal_kick":
			var opt := _best_option(att, 30.0, 6.0)
			if opt != null and randf() < 0.6:
				return acts.pass_ball(taker, opt, opt.position, "pass", 0.5)
			var fw: Footballer = null
			for p in att.players:
				if p.role in ["ST", "CF"]:
					fw = p
					break
			var tgt2: Vector3 = fw.position if fw != null else att.to_world(Vector2(0.15, 0.0))
			return acts.pass_ball(taker, fw, tgt2, "lob", 0.9)
		"free_kick":
			var goal := att.opp_goal()
			var dist := _flat(goal - spot).length()
			if not indirect and dist < 30.0 and absf(spot.z) < 20.0:
				var k := att.opponent.keeper()
				var zside := -signf(k.position.z + randf_range(-0.3, 0.3))
				var target := Vector3(goal.x, randf_range(1.2, 2.1), zside * randf_range(2.3, 3.2))
				return acts.shoot(taker, target, randf_range(0.7, 0.86), true)
			var ft := att.to_team(spot)
			if ft.x > 0.45:
				var cz := randf_range(-5.0, 5.0)
				var cx := (Pitch.HALF_LENGTH - randf_range(7.0, 12.0)) * a
				return acts.pass_ball(taker, null, Vector3(cx, 0.0, cz), "cross", 0.75)
			var opts: Array = m.team_ai[team_idx].evaluate_options(taker, 0.0)
			for o in opts:
				if o["kind"] in ["pass", "lob", "through"] and o.get("receiver") != null:
					return acts.pass_ball(taker, o["receiver"], o["target"], o["kind"], o.get("power", 0.5))
			var r3 := _best_option(att, 30.0, 4.0)
			if r3 != null:
				return acts.pass_ball(taker, r3, r3.position, "pass", 0.5)
			return false
		"penalty":
			var side := float(att.attack_dir)
			var zc: float = (-1.0 if randi() % 2 == 0 else 1.0) * randf_range(1.6, 3.1)
			if randf() < 0.1:
				zc = randf_range(-0.6, 0.6)
			var target2 := Vector3(Pitch.HALF_LENGTH * side, randf_range(0.25, 1.6), zc)
			return acts.shoot(taker, target2, randf_range(0.72, 0.88), false)
	return false


## nearest open team-mate within range with a clear lane
func _best_option(att: Team, max_d: float, min_free: float) -> Footballer:
	var ai = m.team_ai[att.index]
	var best: Footballer = null
	var bs := -INF
	for q in att.players:
		if q == taker or q.keeper:
			continue
		var d: float = q.position.distance_to(spot)
		if d < 4.0 or d > max_d:
			continue
		var free := INF
		for o in att.opponent.players:
			free = minf(free, o.position.distance_to(q.position))
		if free < min_free * 0.5:
			continue
		var lane: float = ai._lane_clearance(spot, q.position)
		var s: float = minf(free, 10.0) * 0.5 + minf(lane, 5.0) * 0.6 - d * 0.05 + q.position.x * att.attack_dir * 0.02
		if s > bs:
			bs = s
			best = q
	return best
