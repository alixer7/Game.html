class_name TeamAI
extends RefCounted
## Team-level AI: roles (chase / press / cover / mark / support / run), positioning,
## and on-ball decision making for every player the human is not controlling.

enum Role { SHAPE, CHASE, PRESS, COVER, MARK, SUPPORT, RUN, CARRIER, KEEPER, SETPIECE }

class Brain:
	var role := Role.SHAPE
	var target := Vector3.ZERO
	var speed := 0.0
	var sprint := false
	var face := Vector3.ZERO
	var strafe := false
	var mark = null
	var decide_t := 0.0
	var tackle_cd := 0.0
	var support_t := 0.0
	var support_pt := Vector3.INF
	var run_t := 0.0
	var dribble_dir := Vector3.ZERO
	var hold_t := 0.0
	var kick_cd := 0.0
	var react := 0.2
	var last_from = null       # team-mate who passed the ball to this player
	var last_from_t := -100.0

var team: Team
var game  # Match
var brains: Array = []
var skill := 1.0          # 0.6 easy .. 1.25 legendary
var _accum := 0.0
var _pred := PackedVector3Array()
var _pred_dt := 0.1
var chaser = null
var chase_point := Vector3.ZERO
var presser = null
var coverer = null
var first_time := INF
var poss_t := 0.0         # how long this spell of possession has lasted
var team_press_until := -1.0   # team pressure called by the human (flick PRESS up)

## a long ball gives up control (second balls, aerial duels, isolated receiver):
## teams only go long when it is clearly better than building through midfield
const LONG_BALL_COST := 0.09


func setup(p_team: Team, p_game, difficulty: int) -> void:
	team = p_team
	game = p_game
	skill = [0.62, 0.85, 1.05, 1.25][clampi(difficulty, 0, 3)]
	brains.clear()
	for p in team.players:
		var b := Brain.new()
		b.react = lerpf(0.34, 0.12, clampf((skill - 0.6) / 0.65, 0.0, 1.0))
		brains.append(b)


func brain(p: Footballer) -> Brain:
	return brains[p.slot]


func on_pass_received(p: Footballer, from) -> void:
	var b: Brain = brains[p.slot]
	b.last_from = from
	b.last_from_t = game.ball.sim_time


# =====================================================================
# main update
# =====================================================================

func update(dt: float, human_player) -> void:
	poss_t = poss_t + dt if team.in_possession else 0.0
	_accum += dt
	if _accum >= 0.1:
		_accum = 0.0
		_plan(human_player)
	for p in team.players:
		var b: Brain = brains[p.slot]
		b.tackle_cd = maxf(0.0, b.tackle_cd - dt)
		b.kick_cd = maxf(0.0, b.kick_cd - dt)
		b.decide_t -= dt
		if p == human_player:
			continue
		_steer(p, b, dt)


## ball positions every _pred_dt seconds, taken from the match's shared path
## (the same integration, so the same flight as ball.predict(duration, _pred_dt))
func _predict(duration: float) -> PackedVector3Array:
	var full: PackedVector3Array = game.ball_path(duration)
	var stride := maxi(1, int(round(_pred_dt / Match.PATH_DT)))
	var n := int(ceil(duration / _pred_dt - 1e-4))
	var out := PackedVector3Array()
	out.resize(n + 1)
	for i in n + 1:
		out[i] = full[mini(i * stride, full.size() - 1)]
	return out


## heavy planning at 10 Hz
func _plan(human_player) -> void:
	var ball: Ball = game.ball
	_pred = _predict(3.0) if ball.owner_player == null else PackedVector3Array()
	var owner = ball.owner_player
	var we_have: bool = owner != null and owner.team == team.index
	var they_have: bool = owner != null and owner.team != team.index
	# who gets to a loose ball first
	chaser = null
	first_time = INF
	if owner == null and not ball.held:
		for p in team.players:
			if p.keeper and not Pitch.in_penalty_area(_pred_end(), -team.attack_dir, 4.0):
				continue
			if game.actions.is_blocked(p):
				continue
			var it := intercept(p)
			if it[0] < first_time:
				first_time = it[0]
				chaser = p
				chase_point = it[1]
		# the intended receiver of our pass goes for it unless someone is clearly better
		var recv = game.pass_receiver(team.index)
		if recv != null and recv != chaser and not recv.keeper:
			var itr := intercept(recv)
			if float(itr[0]) < first_time + 0.6:
				chaser = recv
				first_time = itr[0]
				chase_point = itr[1]
	# possession with hysteresis: while the ball travels between players the team
	# keeps its attacking (or defending) mind-set unless the other side is
	# clearly going to get there first
	if we_have:
		team.in_possession = true
	elif they_have:
		team.in_possession = false
	elif not ball.held:
		var opp_first: float = game.team_ai[team.opponent.index].first_time
		if ball.last_touch_team == team.index:
			team.in_possession = not (opp_first + 0.4 < first_time)
		else:
			team.in_possession = first_time + 0.4 < opp_first
	presser = null
	coverer = null
	if they_have:
		var best := INF
		var second := INF
		for p in team.players:
			if p.keeper:
				continue
			var t: float = p.time_to_reach(owner.position + owner.vel * 0.4)
			if t < best:
				second = best
				coverer = presser
				best = t
				presser = p
			elif t < second:
				second = t
				coverer = p
	var ball_t := team.to_team(ball.position)
	var marked := {}
	for p in team.players:
		var b: Brain = brains[p.slot]
		if p.keeper:
			b.role = Role.KEEPER
			continue
		if game.set_piece_active():
			b.role = Role.SETPIECE
			continue
		if owner == p:
			b.role = Role.CARRIER
		elif p == chaser and (first_time < 4.0):
			b.role = Role.CHASE
		elif they_have and p == presser:
			b.role = Role.PRESS
		elif they_have and p == coverer:
			# team pressure: the second man closes the carrier down too
			b.role = Role.PRESS if team_pressing() else Role.COVER
		elif they_have or (owner == null and not team.in_possession):
			b.role = Role.MARK
		else:
			b.role = Role.SUPPORT
	# marking assignments (nearest dangerous opponent in each defender's zone)
	if they_have or (owner == null and not team.in_possession):
		_assign_marks(ball_t)
	for p in team.players:
		var b: Brain = brains[p.slot]
		match b.role:
			Role.SUPPORT:
				_plan_support(p, b, ball_t, owner)
			Role.MARK:
				_plan_mark(p, b, ball_t)
			_:
				pass


func _pred_end() -> Vector3:
	return _pred[_pred.size() - 1] if _pred.size() > 0 else game.ball.position


## [time, point] when player p can first reach the (free) ball
func intercept(p: Footballer) -> Array:
	var b: Brain = brains[p.slot]
	if _pred.size() == 0:
		return [p.time_to_reach(game.ball.position), game.ball.position]
	for i in _pred.size():
		var t := i * _pred_dt
		var bp := _pred[i]
		var reach_h := 2.3 if not p.keeper else 2.6
		if bp.y > reach_h:
			continue
		var tr := p.time_to_reach(bp) + b.react
		if tr <= t + 0.05:
			return [t, bp]
	var last := _pred[_pred.size() - 1]
	return [3.0 + p.time_to_reach(last), last]


## Where the intended receiver of a pass takes it. The ball is played to him, so
## he only steps onto its line (the point of its path closest to him) and waits
## for it there; he goes to meet it if it would stop short of him, if he cannot
## get across in time, or if an opponent would get to it first.
## Returns [point, time the ball gets there].
func receive_point(p: Footballer) -> Array:
	var ball: Ball = game.ball
	var path: PackedVector3Array = game.ball_path(4.5)
	var n := path.size()
	var best_i := -1
	var best_d := INF
	for i in n:
		var bp := path[i]
		if bp.y > 1.6:
			continue
		var d := Vector2(bp.x - p.position.x, bp.z - p.position.z).length()
		if d < best_d:
			best_d = d
			best_i = i
	var meet := intercept(p)
	if best_i < 0:
		return [meet[1], meet[0]]
	var pt := path[best_i]
	var t_ball := best_i * Match.PATH_DT
	if best_i == n - 1 and ball.ground_speed() > 0.5:
		# still on its way beyond the prediction: step onto its line now
		var v := Vector3(ball.vel.x, 0.0, ball.vel.z).normalized()
		var rel := Vector3(p.position.x - ball.position.x, 0.0, p.position.z - ball.position.z)
		pt = Vector3(ball.position.x, 0.0, ball.position.z) + v * maxf(0.0, rel.dot(v))
	var t_me := p.time_to_reach(pt) + 0.1
	var opp_first: float = game.team_ai[team.opponent.index].first_time
	if t_me > t_ball or opp_first < t_ball - 0.1:
		return [meet[1], meet[0]]
	return [Vector3(pt.x, 0.0, pt.z), t_ball]


func _assign_marks(ball_t: Vector2) -> void:
	var opps: Array = team.opponent.players.duplicate()
	var free: Array = []
	for p in team.players:
		var b: Brain = brains[p.slot]
		b.mark = null
		if b.role == Role.MARK:
			free.append(p)
	# danger = closeness to our goal
	opps.sort_custom(func(a, c): return team.depth_of(a.position) < team.depth_of(c.position))
	var taken := {}
	for o in opps:
		if o.keeper or o == game.ball.owner_player:
			continue
		var od := team.depth_of(o.position)
		if od > 62.0:
			continue  # far from our goal: zonal cover only
		var best = null
		var bd := INF
		for p in free:
			if taken.has(p):
				continue
			var d: float = p.position.distance_to(o.position)
			var slot_pos := team.shape_target(p.slot, ball_t, false)
			d += slot_pos.distance_to(o.position) * 0.6
			if d < bd:
				bd = d
				best = p
		if best != null and bd < 34.0:
			taken[best] = true
			brains[best.slot].mark = o


# =====================================================================
# role planning
# =====================================================================

func _plan_mark(p: Footballer, b: Brain, ball_t: Vector2) -> void:
	var own_goal := team.own_goal()
	var base := team.shape_target(p.slot, ball_t, false)
	if b.mark != null:
		var o: Footballer = b.mark
		var op := o.position + o.vel * 0.35
		var to_goal := (own_goal - op)
		to_goal.y = 0.0
		var gd := to_goal.length()
		# man-marking near our box, zonal (just leaning towards the man) further out
		var tightness := clampf(1.0 - (gd - 16.0) / 26.0, 0.0, 1.0)
		var dist := lerpf(3.5, 1.3, tightness)
		var goal_side := op + to_goal / maxf(gd, 0.1) * dist
		# lean a little towards the ball (cut the passing lane)
		var bl: Vector3 = game.ball.position - op
		bl.y = 0.0
		goal_side += bl.normalized() * minf(1.2, bl.length() * 0.1)
		b.target = goal_side.lerp(base, 0.15 + 0.6 * (1.0 - tightness))
	else:
		b.target = base
	# keep the back line together (offside trap)
	if p.role in ["CB", "RB", "LB", "RWB", "LWB"]:
		var lx := team.back_line_x(ball_t)
		var tx := b.target.x * team.attack_dir
		var lxa := lx * team.attack_dir
		# don't push higher than the line, don't drop far deeper unless marking
		if b.mark == null:
			b.target.x = lx
		else:
			b.target.x = minf(tx, lxa + 3.0) * team.attack_dir
	b.target = Pitch.clamp_to_pitch(b.target, -0.5)
	var d := p.position.distance_to(b.target)
	b.speed = clampf(d * 1.2, 0.0, p.top_speed(true))
	b.sprint = d > 8.0
	b.face = (game.ball.position - p.position)
	b.strafe = d < 6.0 and team.depth_of(p.position) < 70.0


func _plan_support(p: Footballer, b: Brain, ball_t: Vector2, owner) -> void:
	var base := team.shape_target(p.slot, ball_t, true)
	b.support_t -= 0.1
	var forward := p.role in ["ST", "RW", "LW", "CAM"]
	# forward runs in behind
	if forward and owner != null and owner.team == team.index and owner != p:
		b.run_t -= 0.1
		var line_x := team.offside_line_x()
		var my_x := p.position.x * team.attack_dir
		var carrier_x: float = owner.position.x * team.attack_dir
		var can_run := carrier_x > -15.0 and my_x <= line_x * team.attack_dir - 0.5 and line_x * team.attack_dir < Pitch.HALF_LENGTH - 8.0
		if b.run_t <= 0.0 and can_run and randf() < 0.18 * skill:
			b.run_t = randf_range(2.0, 3.5)
		if b.run_t > 0.0:
			var lane_z := clampf(p.position.z, -22.0, 22.0)
			var run_pt := Vector3((line_x * team.attack_dir + 14.0) * team.attack_dir, 0.0, lane_z * 0.8)
			run_pt = Pitch.clamp_to_pitch(run_pt, -3.0)
			b.target = run_pt
			b.speed = p.top_speed(true)
			b.sprint = true
			b.face = Vector3.ZERO
			b.strafe = false
			b.role = Role.RUN
			return
	# find an open support position near the formation spot
	if b.support_t <= 0.0 or b.support_pt == Vector3.INF:
		b.support_t = randf_range(0.6, 1.1)
		b.support_pt = _best_support_point(p, base, owner)
	b.target = b.support_pt
	var d := p.position.distance_to(b.target)
	b.speed = clampf(d * 1.1, 0.0, p.top_speed(d > 10.0))
	b.sprint = d > 10.0
	b.face = game.ball.position - p.position
	b.strafe = d < 3.0


func _best_support_point(p: Footballer, base: Vector3, owner) -> Vector3:
	var carrier_pos: Vector3 = owner.position if owner != null else game.ball.position
	var best := base
	var best_s := -INF
	var offside_x := team.offside_line_x() * team.attack_dir
	for i in 9:
		var c := base
		if i > 0:
			var ang := TAU * float(i) / 8.0
			c = base + Vector3(cos(ang), 0.0, sin(ang)) * 7.0
		c = Pitch.clamp_to_pitch(c, -1.5)
		var s := 0.0
		# open space
		var nearest := INF
		for o in team.opponent.players:
			nearest = minf(nearest, o.position.distance_to(c))
		s += minf(nearest, 9.0) * 0.5
		# passing lane from the carrier
		var lane := _lane_clearance(carrier_pos, c)
		s += minf(lane, 4.0) * 0.8
		# progression (forwards keep the defence pinned back)
		var depth_w := 0.06
		if p.role in ["ST", "CF"]:
			depth_w = 0.22
		elif p.role in ["RW", "LW", "CAM"]:
			depth_w = 0.12
		s += c.x * team.attack_dir * depth_w
		# stay onside
		if c.x * team.attack_dir > offside_x - 0.5 and c.x * team.attack_dir > 0.0:
			s -= 6.0
		# distance to carrier: not too close, not too far
		var dc := c.distance_to(carrier_pos)
		if dc < 7.0:
			s -= (7.0 - dc) * 0.8
		if dc > 38.0:
			s -= (dc - 38.0) * 0.15
		# spacing with teammates
		for q in team.players:
			if q != p and q.position.distance_to(c) < 7.0:
				s -= (7.0 - q.position.distance_to(c)) * 0.5
		s -= c.distance_to(base) * 0.08
		if s > best_s:
			best_s = s
			best = c
	return best


## smallest distance of an opponent to the segment a-b (passing lane)
func _lane_clearance(a: Vector3, b: Vector3) -> float:
	var m := INF
	var ab := Vector3(b.x - a.x, 0.0, b.z - a.z)
	var l2 := maxf(ab.length_squared(), 1e-4)
	for o in team.opponent.players:
		var ap := Vector3(o.position.x - a.x, 0.0, o.position.z - a.z)
		var t := clampf(ap.dot(ab) / l2, 0.0, 1.0)
		var d := (ap - ab * t).length()
		m = minf(m, d)
	return m


# =====================================================================
# per tick steering + actions
# =====================================================================

func _steer(p: Footballer, b: Brain, dt: float) -> void:
	if p.state != Footballer.State.MOVE and not (p.state == Footballer.State.ACTION and p.can_act()):
		return
	match b.role:
		Role.KEEPER:
			game.keeper_ai.tick(p, team, dt)
		Role.CARRIER:
			_carrier_tick(p, b, dt)
		Role.CHASE:
			_chase_tick(p, b)
		Role.PRESS:
			_press_tick(p, b, dt)
		Role.COVER:
			_cover_tick(p, b)
		Role.SETPIECE:
			game.set_piece_steer(p)
		_:
			_go_to(p, b.target, b.speed, b.sprint, b.face, b.strafe)


func _go_to(p: Footballer, target: Vector3, spd: float, sprint: bool, face := Vector3.ZERO, strafe := false) -> void:
	var d := target - p.position
	d.y = 0.0
	var dist := d.length()
	if dist < 0.35:
		p.stop_move()
		if face != Vector3.ZERO:
			p.want_face = Vector3(face.x, 0.0, face.z).normalized()
		return
	# arrival: slow down when close
	var s := minf(spd, dist * 1.6 + 0.6)
	if strafe and face != Vector3.ZERO:
		p.set_strafe(d, minf(s, 3.2), face)
	else:
		p.set_move(d, s, sprint and dist > 4.0)


func _chase_tick(p: Footballer, b: Brain) -> void:
	var ball: Ball = game.ball
	var acts = game.actions
	var to_ball := ball.position - p.position
	to_ball.y = 0.0
	var bd := to_ball.length()
	if ball.owner_player == null and not ball.held and p.state == Footballer.State.MOVE:
		# aerial ball coming down near us: control it if nobody is challenging,
		# otherwise attack it with the head
		if ball.position.y > 1.1 and bd < 7.0 and ball.vel.y < 2.0:
			var contested := false
			for o in team.opponent.players:
				if o.position.distance_to(p.position) < 3.5:
					contested = true
					break
			if not contested and ball.vel.y < 0.5:
				if acts.try_receive(p, acts.default_touch_dir(p)):
					return
			elif _try_header(p):
				return
		# first-time shot on a slow ball in the box
		if bd < 1.6 and ball.position.y < 0.6 and ball.ground_speed() < 7.0 and Pitch.in_penalty_area(p.position, team.attack_dir, 1.0):
			if shot_xg(p.position) > 0.12 and acts.shoot(p, Vector3(team.opp_goal_x(), randf_range(0.3, 1.4), _shot_aim_z(p)), randf_range(0.6, 0.85)):
				return
		# controlled first touch with a trap / control animation
		if bd < 9.0 and acts.try_receive(p, acts.default_touch_dir(p)):
			return
	var tgt := chase_point
	if _pred.size() == 0 or ball.ground_speed() < 1.0:
		tgt = ball.position
	elif ball.owner_player == null and game.pass_receiver(team.index) == p:
		# the pass is for him: it comes to him, he waits for it on its line
		tgt = receive_point(p)[0]
	var d := tgt - p.position
	d.y = 0.0
	var dist := d.length()
	p.set_move(d, p.top_speed(true) if dist > 1.0 else maxf(2.0, dist * 4.0), dist > 3.0)
	# slow down to arrive with control
	if bd < 2.5 and ball.position.y < 0.8:
		p.set_move(to_ball, clampf(bd * 3.0, 1.5, p.top_speed(false)), false)
	elif dist < 1.5:
		p.stop_move()
		p.face_towards(ball.position)


## decides what to do with a high ball and starts the header animation
func _try_header(p: Footballer) -> bool:
	var acts = game.actions
	var pos := p.position
	var f := team.to_team(pos)
	if Pitch.in_penalty_area(pos, team.attack_dir, 2.0) and shot_xg(pos) > 0.05:
		var tgt := Vector3(team.opp_goal_x(), randf_range(0.2, 1.2), _shot_aim_z(p))
		return acts.header(p, "shot", tgt, 0.8)
	if f.x < -0.45:
		var side := signf(pos.z + randf_range(-3.0, 3.0))
		var clr := pos + Vector3(team.attack_dir * 20.0, 0.0, side * 14.0)
		return acts.header(p, "clear", Pitch.clamp_to_pitch(clr, -3.0), 1.0)
	# header pass to the best placed team-mate ahead
	var best = null
	var bs := -INF
	for q in team.players:
		if q == p or q.keeper:
			continue
		var d: float = q.position.distance_to(pos)
		if d < 5.0 or d > 25.0:
			continue
		var s: float = (q.position.x - pos.x) * team.attack_dir * 0.05 + minf(_lane_clearance(pos, q.position), 4.0) * 0.3 - d * 0.02
		if s > bs:
			bs = s
			best = q
	var tgt2: Vector3 = best.position if best != null else pos + Vector3(team.attack_dir * 12.0, 0.0, 0.0)
	return acts.header(p, "pass", tgt2, 0.6)


## team pressure (called by the human player): for a few seconds the two
## nearest men hunt the ball together
func team_pressing() -> bool:
	return game.ball.sim_time < team_press_until


func start_team_press(duration := 4.0) -> void:
	team_press_until = game.ball.sim_time + duration
	_accum = 1.0  # re-plan now


func _press_tick(p: Footballer, b: Brain, dt: float) -> void:
	var carrier = game.ball.owner_player
	if carrier == null:
		_go_to(p, b.target, b.speed, b.sprint)
		return
	var own_goal := team.own_goal()
	var cp: Vector3 = carrier.position + carrier.vel * 0.25
	var to_goal := own_goal - cp
	to_goal.y = 0.0
	var gside := cp + to_goal.normalized() * 1.5
	if p != presser:
		# the second presser closes the other side, cutting off the escape route
		var side := Vector3(-to_goal.z, 0.0, to_goal.x).normalized()
		if side.dot(p.position - cp) < 0.0:
			side = -side
		gside = cp + to_goal.normalized() * 0.6 + side * 1.4
	var d := gside - p.position
	d.y = 0.0
	var dist := d.length()
	var ball_d := p.position.distance_to(game.ball.position)
	var face: Vector3 = carrier.position - p.position
	if dist > 4.0:
		p.set_move(d, p.top_speed(true), dist > 8.0)
	else:
		# jockey: stay goal side, facing the attacker
		var match_v: Vector3 = carrier.vel * 0.9 + d * 2.0
		var ms := minf(match_v.length(), 6.5)
		p.set_strafe(match_v, ms, face)
	# tackle attempts
	if b.tackle_cd <= 0.0 and ball_d < 2.0 and p.can_act():
		var exposed: bool = carrier.position.distance_to(game.ball.position) > 0.75
		# the ball in front of the defender (he is goal side and facing it) is the moment to go in
		var in_front: bool = p.forward().dot((game.ball.position - p.position).normalized()) > 0.6
		var chance := (0.008 + 0.018 * p.defending) * skill
		if exposed:
			chance *= 3.5
		if in_front:
			chance *= 1.8
		if randf() < chance:
			game.try_tackle(p, false)
			b.tackle_cd = randf_range(0.9, 1.8) / skill
	# slide when chasing a runner from the side / behind
	if b.tackle_cd <= 0.0 and ball_d < 3.2 and ball_d > 1.6 and carrier.speed() > 4.5 and p.can_act():
		var behind: bool = (p.position - carrier.position).dot(carrier.vel.normalized()) < 0.5
		if behind and randf() < 0.006 * skill * (0.5 + p.defending):
			game.try_tackle(p, true)
			b.tackle_cd = 2.5


func _cover_tick(p: Footballer, b: Brain) -> void:
	var carrier = game.ball.owner_player
	if carrier == null:
		_go_to(p, b.target, b.speed, b.sprint)
		return
	var own_goal := team.own_goal()
	var to_goal: Vector3 = own_goal - carrier.position
	to_goal.y = 0.0
	var tgt: Vector3 = carrier.position + to_goal.normalized() * minf(8.0, to_goal.length() * 0.4)
	tgt.z = lerpf(tgt.z, 0.0, 0.25)
	_go_to(p, tgt, p.top_speed(true), p.position.distance_to(tgt) > 6.0, carrier.position - p.position, p.position.distance_to(tgt) < 4.0)


# =====================================================================
# on-ball decisions
# =====================================================================

func _carrier_tick(p: Footballer, b: Brain, dt: float) -> void:
	if not p.has_ball():
		return
	var pressure := _pressure(p)
	# shield the ball with short touches when an opponent is close
	p.tight_control = pressure > 0.5
	if b.decide_t > 0.0 and p.state == Footballer.State.MOVE:
		# keep dribbling towards the chosen direction
		if b.dribble_dir != Vector3.ZERO:
			var spd := p.top_speed(pressure < 0.5 and b.sprint)
			p.set_move(b.dribble_dir, spd * (0.75 if pressure > 0.6 else 1.0), b.sprint)
		return
	b.decide_t = lerpf(0.5, 0.2, clampf((skill - 0.6) / 0.65, 0.0, 1.0)) * randf_range(0.8, 1.2)
	if b.kick_cd > 0.0:
		return
	var opts := evaluate_options(p, pressure)
	var best: Dictionary = opts[0] if opts.size() > 0 else {}
	if best.is_empty():
		return
	if game.has_meta("ai_debug"):
		var parts: Array = []
		for o in opts.slice(0, 4):
			var r = o.get("receiver")
			var desc: String = o["kind"]
			if r != null:
				desc += ">" + r.role
			elif o["kind"] == "dribble":
				var dv: Vector3 = o["dir"]
				desc += "(%.0f deg)" % rad_to_deg(atan2(-dv.z, dv.x * team.attack_dir))
			parts.append("%s %.3f%s" % [desc, o["score"], (" ok=%.2f" % o["ok"]) if o.has("ok") and float(o["ok"]) >= 0.0 else ""])
		print("[%s] T%d %s@(%.0f,%.0f) f=%.2f pr=%.2f tempo=%.1f | %s" % [game.clock_text(), team.index, p.role, p.position.x, p.position.z, team.to_team(p.position).x, pressure, poss_t, " | ".join(parts)])
	match best["kind"]:
		"shot":
			game.perform_shot(p, best["target"], best["power"], false)
			b.kick_cd = 0.6
		"pass", "through", "lob", "cross", "clear":
			game.set_meta("ai_pass_ok", best.get("ok", -1.0))
			game.perform_pass(p, best.get("receiver"), best["target"], best["kind"], best.get("power", 0.6))
			b.kick_cd = 0.6
		"dribble":
			b.dribble_dir = best["dir"]
			b.sprint = best.get("sprint", false)
			p.set_move(b.dribble_dir, p.top_speed(b.sprint), b.sprint)


func _pressure(p: Footballer) -> float:
	var nearest := INF
	for o in team.opponent.players:
		nearest = minf(nearest, o.position.distance_to(p.position))
	return clampf(1.0 - (nearest - 1.5) / 6.0, 0.0, 1.0)


## threat value of a position (team frame based expected-threat approximation)
func zone_value(pt: Vector3) -> float:
	var f := team.to_team(pt)
	var x := clampf((f.x + 1.0) * 0.5, 0.0, 1.0)
	var central := 1.0 - clampf(absf(f.y), 0.0, 1.0)
	var v := 0.04 + 0.5 * pow(x, 2.2)
	if x > 0.78:
		v += 0.35 * central * smoothstep(0.78, 0.95, x)
	return v


## chance a shot from p scores (rough xG with blockers and keeper)
func shot_xg(from: Vector3) -> float:
	var goal := team.opp_goal()
	var d := Vector2(from.x - goal.x, from.z - goal.z).length()
	var a1 := Vector2(goal.x - from.x, -Pitch.GOAL_HALF_WIDTH - from.z)
	var a2 := Vector2(goal.x - from.x, Pitch.GOAL_HALF_WIDTH - from.z)
	var ang := absf(a1.angle_to(a2))
	var xg := clampf(ang * 0.55 * exp(-d / 22.0) + 0.02, 0.0, 0.8)
	if d > 30.0:
		xg *= 0.3
	# blockers in the shooting cone
	for o in team.opponent.players:
		if o.keeper:
			continue
		var to_o := Vector2(o.position.x - from.x, o.position.z - from.z)
		var to_g := Vector2(goal.x - from.x, goal.z - from.z)
		if to_o.length() < to_g.length() and absf(to_o.angle_to(to_g)) < ang * 0.6 + 0.08:
			xg *= 0.55
	return xg


## returns options sorted best first: [{kind, target, receiver, score, power, dir}]
## Each option is scored as an expected value: P(success) * threat of the position
## it leads to - P(failure) * cost of losing the ball where it happens.
func evaluate_options(p: Footballer, pressure: float) -> Array:
	var out: Array = []
	var pos := p.position
	var fwd_vec := Vector3(team.attack_dir, 0.0, 0.0)
	var ft := team.to_team(pos)
	var cur_val := zone_value(pos)
	# the longer we keep it without getting anywhere, the more we risk
	var tempo := clampf(poss_t / 10.0, 0.0, 1.0)
	var risk_f := 1.0 - 0.3 * tempo
	var loss_cost := _loss_cost(ft.x) * risk_f
	var prog_w := 0.5 + 0.5 * tempo
	var exec_skill := clampf(skill, 0.7, 1.25)
	var b: Brain = brains[p.slot]
	var bounce_back = b.last_from if game.ball.sim_time - b.last_from_t < 4.0 else null
	# metres gained towards goal are worth something by themselves (directness);
	# going backwards is only free when we are under pressure
	var gain_w := 0.004 + 0.002 * tempo
	var back_w := 0.004 * (1.0 - pressure)
	# --- shot
	var goal := team.opp_goal()
	var dist_goal := Vector2(pos.x - goal.x, pos.z - goal.z).length()
	if dist_goal < 34.0:
		var xg := shot_xg(pos)
		var aim_z := _shot_aim_z(p)
		var power := clampf(0.55 + dist_goal / 50.0, 0.6, 1.0)
		var shot_score := xg * (0.8 + 0.4 * p.shooting) * 3.3 * exec_skill
		if dist_goal > 18.0 and pressure < 0.5:
			shot_score += 0.05 * p.shot_power
		out.append({"kind": "shot", "target": Vector3(goal.x, randf_range(0.4, 1.6), aim_z), "power": power, "score": shot_score})
	# --- passes
	for r in team.players:
		if r == p:
			continue
		var rp: Vector3 = r.position
		var dist := pos.distance_to(rp)
		if dist < 5.0 or dist > 55.0:
			continue
		if r.keeper and (team.depth_of(pos) > 40.0 or pressure < 0.7):
			continue
		if game.is_offside_position(r, team):
			continue
		var power := clampf(0.35 + dist / 45.0, 0.4, 1.0)
		var arrive := lerpf(5.0, 10.0, power)
		var lt := KickSolver.lead_target(pos, rp, r.vel, arrive, 0.55)
		var tgt: Vector3 = lt[0]
		var t_ball: float = lt[1]
		if not Pitch.in_pitch(tgt, -0.3):
			continue
		var exec := 1.0 - dist * (1.0 - p.passing) * 0.006
		var val := zone_value(tgt) * (1.0 - 0.3 * _pressure_at(tgt))
		var ok := _pass_safety(pos, tgt, t_ball, r, arrive) * exec
		var lane_loss := _loss_cost((ft.x + team.to_team(tgt).x) * 0.5) * risk_f
		var score := ok * val - (1.0 - ok) * lane_loss + prog_w * ok * (val - cur_val) + ok * _gain_term((tgt.x - pos.x) * team.attack_dir, gain_w, back_w)
		if r == bounce_back and pressure < 0.6:
			score -= 0.06  # no aimless ping-pong with the player who just gave it
		var kind := "pass"
		var ltgt := Pitch.clamp_to_pitch(rp + Vector3(r.vel.x, 0.0, r.vel.z) * clampf(dist / 17.0, 1.2, 3.0) * 0.8, -1.0)
		# long balls in the air only as an outlet under pressure or to switch play
		if dist > 26.0 and (pressure > 0.7 or absf(ltgt.z - pos.z) > 24.0):
			var flight := clampf(dist / 17.0, 1.2, 3.0)
			var lok := _lob_safety(ltgt, r, flight) * (1.0 - dist * (1.0 - p.passing) * 0.008)
			var lval := zone_value(ltgt) * 0.9 * (1.0 - 0.3 * _pressure_at(ltgt))
			var lloss := _loss_cost(team.to_team(ltgt).x) * risk_f
			var lscore := lok * lval - (1.0 - lok) * lloss + prog_w * lok * (lval - cur_val) + lok * _gain_term((ltgt.x - pos.x) * team.attack_dir, gain_w, back_w)
			lscore -= LONG_BALL_COST
			if lscore > score:
				score = lscore
				tgt = ltgt
				kind = "lob"
				ok = lok
				power = clampf(dist / 45.0, 0.4, 1.0)
		out.append({"kind": kind, "target": tgt, "receiver": r, "score": score, "power": power, "ok": ok})
		# through ball into the run of a forward
		var run_fwd: float = r.vel.dot(fwd_vec)
		if run_fwd > 3.0 and r.role in ["ST", "CF", "RW", "LW", "CAM", "RM", "LM", "RB", "LB", "RWB", "LWB", "CM"]:
			var lead := KickSolver.lead_target(pos, rp, r.vel, 4.0, 1.25)
			var ttgt: Vector3 = lead[0]
			ttgt += fwd_vec * 3.0
			ttgt = Pitch.clamp_to_pitch(ttgt, -2.0)
			var saf2 := _pass_safety(pos, ttgt, lead[1], r, 4.0)
			var keeper_d: float = team.opponent.keeper().position.distance_to(ttgt)
			if keeper_d < 8.0:
				saf2 *= 0.5
			var ok2 := saf2 * (0.8 + 0.2 * p.passing)
			var tval := zone_value(ttgt)
			var sc2 := ok2 * tval - (1.0 - ok2) * _loss_cost(team.to_team(ttgt).x) * risk_f + prog_w * ok2 * (tval - cur_val) + ok2 * _gain_term((ttgt.x - pos.x) * team.attack_dir, gain_w, back_w)
			out.append({"kind": "through", "target": ttgt, "receiver": r, "score": sc2, "power": 0.6, "ok": ok2})
	# --- ball in behind the defence for a forward to run onto
	var line_w := team.offside_line_x() * team.attack_dir
	var opp_keeper: Footballer = team.opponent.keeper()
	if line_w < Pitch.HALF_LENGTH - 14.0:
		for r in team.players:
			if r == p or r.keeper or not (r.role in ["ST", "CF", "RW", "LW", "CAM", "RM", "LM"]):
				continue
			if game.is_offside_position(r, team):
				continue
			var running: bool = brains[r.slot].role == Role.RUN or r.vel.dot(fwd_vec) > 2.5
			if not running:
				continue
			var rx: float = r.position.x * team.attack_dir
			if rx < line_w - 12.0 or rx < pos.x * team.attack_dir - 4.0:
				continue
			var tx := minf(line_w + 7.0 + 4.0 * r.pace, Pitch.HALF_LENGTH - 9.0)
			var tz := clampf(r.position.z + r.vel.z * 0.6, -26.0, 26.0)
			var ttgt := Vector3(tx * team.attack_dir, 0.0, tz)
			var tdist := pos.distance_to(ttgt)
			if tdist < 8.0 or tdist > 48.0:
				continue
			var t_run: float = r.time_to_reach(ttgt) + 0.1
			# race against the defenders and the keeper
			var t_opp := INF
			for o in team.opponent.players:
				if o.sent_off:
					continue
				var to_t: float = o.time_to_reach(ttgt) + (0.05 if o.keeper else 0.15)
				t_opp = minf(t_opp, to_t)
			var race := clampf(0.5 + (t_opp - t_run) * 1.2, 0.03, 0.95)
			if race < 0.25:
				continue
			var tval := zone_value(ttgt)
			# along the ground if the lane is open, otherwise lofted over the line
			var t_ball := KickSolver.roll_time(KickSolver.ground_speed_for(tdist, 3.5), tdist)
			var lane := _pass_safety(pos, ttgt, t_ball, null, 3.5, 0.7)
			var timing := clampf(1.0 - maxf(0.0, t_ball - t_run - 0.4) * 0.4, 0.3, 1.0)
			var g_ok := lane * race * timing * (0.8 + 0.2 * p.passing)
			var l_ok := race * (0.5 + 0.25 * p.passing) * clampf(1.15 - tdist / 60.0, 0.5, 1.0)
			var kind2 := "through"
			var ok3 := g_ok
			if l_ok > g_ok + 0.05:
				kind2 = "lob"
				ok3 = l_ok
			var sc3 := ok3 * tval - (1.0 - ok3) * _loss_cost(team.to_team(ttgt).x) * risk_f + prog_w * ok3 * (tval - cur_val) + ok3 * _gain_term((ttgt.x - pos.x) * team.attack_dir, gain_w, back_w)
			if kind2 == "lob":
				sc3 -= LONG_BALL_COST * 0.6
			out.append({"kind": kind2, "target": ttgt, "receiver": r, "score": sc3, "power": 0.3 if kind2 == "through" else clampf(tdist / 45.0, 0.4, 1.0), "ok": ok3})
	# --- cross from wide in the final third
	if ft.x > 0.58 and absf(ft.y) > 0.4:
		var cross := _cross_option(p, ft, loss_cost)
		if not cross.is_empty():
			out.append(cross)
	# --- dribble / carry
	var near_opps: Array = []
	for o in team.opponent.players:
		if not o.sent_off and o.position.distance_to(pos) < 15.0:
			near_opps.append(o)
	var best_dir := Vector3.ZERO
	var best_ds := -INF
	var best_keep := 0.0
	for i in 16:
		var ang := TAU * float(i) / 16.0
		var dir := Vector3(cos(ang), 0.0, sin(ang))
		var ahead := pos + dir * 7.0
		if not Pitch.in_pitch(ahead, -1.5):
			continue
		var keep := _carry_keep(p, dir, 7.0, near_opps, pressure)
		var aval := zone_value(ahead)
		var ds := keep * aval - (1.0 - keep) * loss_cost + prog_w * keep * (aval - cur_val) + keep * _gain_term(dir.x * team.attack_dir * 7.0, gain_w, back_w)
		# keep going the way we are going: constant turning looks (and is) aimless
		if b.dribble_dir != Vector3.ZERO:
			ds -= 0.03 * (1.0 - dir.dot(b.dribble_dir)) * 0.5
		if ds > best_ds:
			best_ds = ds
			best_dir = dir
			best_keep = keep
	if best_dir != Vector3.ZERO:
		out.append({"kind": "dribble", "dir": best_dir, "score": best_ds, "sprint": best_keep > 0.8 and best_dir.dot(fwd_vec) > 0.3})
	# --- clearance when under pressure deep in our half
	if ft.x < -0.5 and pressure > 0.6:
		var clr := Vector3((Pitch.HALF_LENGTH * 0.25) * team.attack_dir, 0.0, signf(pos.z + 0.01) * 22.0)
		out.append({"kind": "clear", "target": clr, "receiver": null, "score": 0.04 + pressure * 0.2, "power": 1.0})
	# imperfect decisions on lower difficulty
	for o in out:
		o["score"] += randf_range(-0.04, 0.04) / skill
	out.sort_custom(func(a, c): return a["score"] > c["score"])
	return out


## cross towards the most open team-mate in the box (or a dangerous zone)
func _cross_option(p: Footballer, ft: Vector2, loss_cost: float) -> Dictionary:
	var in_box := 0
	var best_r = null
	var best_free := -INF
	for r in team.players:
		if r == p or not Pitch.in_penalty_area(r.position, team.attack_dir, 3.0):
			continue
		in_box += 1
		var free := INF
		for o in team.opponent.players:
			if not o.keeper:
				free = minf(free, o.position.distance_to(r.position))
		if free > best_free:
			best_free = free
			best_r = r
	if best_r == null:
		return {}
	var defenders := 0
	for o in team.opponent.players:
		if not o.keeper and Pitch.in_penalty_area(o.position, team.attack_dir, 1.0):
			defenders += 1
	var win := clampf(0.22 + 0.12 * in_box - 0.05 * defenders + 0.04 * minf(best_free, 4.0) + 0.1 * (p.passing - 0.6), 0.08, 0.7)
	var tgt: Vector3 = best_r.position + Vector3(best_r.vel.x, 0.0, best_r.vel.z) * 0.9
	tgt.x = clampf(tgt.x * team.attack_dir, Pitch.HALF_LENGTH - 15.0, Pitch.HALF_LENGTH - 4.5) * team.attack_dir
	tgt.z = clampf(tgt.z, -9.0, 9.0)
	# a ball into the box from the flank is the natural end of wide play
	var score := win * 0.75 - (1.0 - win) * loss_cost * 0.4 + 0.08 * clampf((ft.x - 0.55) * 4.0, 0.0, 1.0) + 0.04 * clampf((absf(ft.y) - 0.45) * 3.0, 0.0, 1.0)
	return {"kind": "cross", "target": tgt, "receiver": best_r, "score": score, "power": clampf(0.5 + absf(ft.y) * 0.3, 0.5, 0.9)}


func _shot_aim_z(p: Footballer) -> float:
	var k: Footballer = team.opponent.keeper()
	var side := -1.0 if k.position.z > 0.0 else 1.0
	if randf() < 0.3:
		side = -side
	return side * randf_range(1.8, 3.2)


func _pressure_at(pt: Vector3) -> float:
	var nearest := INF
	for o in team.opponent.players:
		nearest = minf(nearest, o.position.distance_to(pt))
	return clampf(1.0 - (nearest - 1.0) / 5.0, 0.0, 1.0)


static func _gain_term(gain_m: float, gain_w: float, back_w: float) -> float:
	return gain_m * gain_w if gain_m > 0.0 else gain_m * back_w


## threat conceded if the ball is lost at team-frame depth fx (the opponent's
## zone value at that spot)
func _loss_cost(fx: float) -> float:
	var x := clampf((fx + 1.0) * 0.5, 0.0, 1.0)
	return 0.03 + 0.42 * (1.0 - x) * (1.0 - x)


## chance to keep the ball while carrying it `dist` metres along dir: can an
## opponent get to the ball's path before the carrier gets there?
func _carry_keep(p: Footballer, dir: Vector3, dist: float, opps: Array, pressure: float) -> float:
	var pos := p.position
	var spd := p.top_speed(false) + 0.8
	var skill_f := 1.2 - 0.6 * p.dribbling
	# turning with the ball and getting going again costs time
	var cur_dir := p.forward()
	if p.speed() > 1.0:
		cur_dir = Vector3(p.vel.x, 0.0, p.vel.z).normalized()
	var turn_t := (1.0 - cur_dir.dot(dir)) * 0.5 * 0.5 + maxf(0.0, 1.0 - p.vel.dot(dir) / spd) * 0.35
	# a defender in contact can nick it whichever way we go
	var keep := 1.0 - pressure * pressure * 0.3 * skill_f
	for o in opps:
		var worst := 0.0
		for i in 4:
			var s_u := dist * (float(i) + 1.0) / 4.0
			var pt := pos + dir * s_u
			var tb := s_u / spd + turn_t
			var to_pt: Vector3 = pt - o.position
			to_pt.y = 0.0
			var d := to_pt.length()
			var t_need := 0.0
			if d > 0.9:
				t_need = o.time_to_reach(o.position + to_pt * ((d - 0.9) / d)) + 0.1
			worst = maxf(worst, clampf(0.55 - (t_need - tb) * 1.6, 0.0, 0.8))
		keep *= 1.0 - worst * skill_f * (0.6 + 0.6 * o.defending)
	return clampf(keep, 0.05, 0.98)


## probability that a ground pass reaches the receiver. Every opponent near the
## lane is tested at several points of the ball's (decelerating) path: can he get
## within reach of the ball before it passes, counting the kick wind-up?
func _pass_safety(from: Vector3, to: Vector3, t_ball: float, recv, arrive := 7.5, u_max := 1.0) -> float:
	var p_ok := 1.0
	var seg := to - from
	seg.y = 0.0
	var dist := seg.length()
	if dist < 0.1:
		return 1.0
	var dir := seg / dist
	# constant-deceleration approximation of the rolling ball
	var v0 := 2.0 * dist / maxf(t_ball, 0.05) - arrive
	var decel := 0.0
	if v0 > arrive:
		decel = (v0 - arrive) / t_ball
	else:
		v0 = dist / maxf(t_ball, 0.05)
	const WINDUP := 0.22
	const REACH := 0.65
	var lat_bound := 2.5 + 7.5 * (t_ball + WINDUP)
	for o in team.opponent.players:
		if o.sent_off:
			continue
		var rel: Vector3 = o.position - from
		rel.y = 0.0
		var along := rel.dot(dir)
		if along < -2.0 or along > dist + 3.0:
			continue
		var lat := (rel - dir * along).length()
		if lat > lat_bound:
			continue
		var worst := 0.0
		for i in 8:
			var u := (float(i) + 0.6) / 8.0 * u_max
			var s_u := u * dist
			var tb := WINDUP
			var vb := v0
			if decel > 0.0:
				var disc := maxf(v0 * v0 - 2.0 * decel * s_u, 0.0)
				vb = sqrt(disc)
				tb += (v0 - vb) / decel
			else:
				tb += s_u / v0
			var pt := from + dir * s_u
			var to_pt: Vector3 = pt - o.position
			to_pt.y = 0.0
			var d := to_pt.length()
			var t_need := 0.0
			if d > REACH:
				t_need = o.time_to_reach(o.position + to_pt * ((d - REACH) / d)) + 0.1
			var margin := t_need - tb
			var risk := clampf(0.85 - margin * 2.0, 0.0, 0.92)
			# fast balls are harder to cut out
			risk *= clampf(1.2 - vb * 0.025, 0.72, 1.0)
			worst = maxf(worst, risk)
		p_ok *= 1.0 - worst
	if recv != null:
		var tr: float = recv.time_to_reach(to)
		if tr > t_ball + 0.5:
			p_ok *= clampf(1.0 - (tr - t_ball - 0.5) * 0.5, 0.1, 1.0)
	return p_ok


func _lob_safety(to: Vector3, recv, t_flight: float) -> float:
	# race to the landing spot: whoever is there when the ball comes down wins it
	# (both there in time = an aerial duel, roughly a coin toss)
	var t_r: float = maxf(recv.time_to_reach(to), t_flight)
	var t_o := INF
	for o in team.opponent.players:
		if o.sent_off:
			continue
		t_o = minf(t_o, maxf(o.time_to_reach(to) + (0.05 if o.keeper else 0.15), t_flight))
	var race := clampf(0.5 + (t_o - t_r) * 1.3, 0.05, 0.95)
	# bringing a long ball down is harder than a pass to feet
	return race * (0.72 + 0.2 * recv.dribbling)
