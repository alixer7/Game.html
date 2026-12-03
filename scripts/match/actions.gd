class_name MatchActions
extends RefCounted
## Ball actions shared by the human controller and the AI: passes, through balls,
## lobs, crosses, clearances, shots, headers, receiving (first touch), tackles, and
## the per-tick ball/player interactions (claims of a free ball, contests, blocks,
## interceptions of loose dribbles, keeper catches).
##
## Every kick is performed by an animation clip whose contact frame is time-warped
## onto the ball; the ball is launched at the contact frame with a velocity solved
## by KickSolver (drag, spin and rolling resistance aware), plus a skill-based error.

const GROUND_EXCLUDE := ["lastditch", "header", "throw", "bicycle", "zidane", "headerdive", "nonbase", "slide", "special"]
## passes in the air: lofted pass, driven ("stunning") lofted pass, lofted and
## driven through balls (flicks of the PASS / THROUGH buttons), crosses, clearances
const AIR_PASSES := ["lob", "lob_low", "through_lob", "through_lob_low", "cross", "clear"]
const KICK_KINDS := ["receive", "header", "pass", "shot", "through", "lob", "lob_low", "through_lob", "through_lob_low", "cross", "clear", "volley"]
const BLOCK_AFTER_KICK := 0.32

var m   # Match
var ball: Ball
var _block_until := {}       # player -> ball.sim_time until which he cannot claim


func _init(p_match) -> void:
	m = p_match
	ball = m.ball


static func _flat(v: Vector3) -> Vector3:
	return Vector3(v.x, 0.0, v.z)


func now() -> float:
	return ball.sim_time


func block_claim(p: Footballer, t := BLOCK_AFTER_KICK) -> void:
	_block_until[p] = now() + t


func is_blocked(p: Footballer) -> bool:
	return now() < float(_block_until.get(p, -1.0))


# =====================================================================
# per tick interactions
# =====================================================================

func update(_dt: float) -> void:
	if ball.held:
		return
	_update_owner()
	_update_blocks()
	if ball.owner_player == null:
		_update_claims()
	else:
		_update_steals()


func _update_owner() -> void:
	var o = ball.owner_player
	if o == null:
		return
	var dh := _flat(ball.position - o.position).length()
	if o.state == Footballer.State.DOWN and dh > 0.6:
		o.release_ball()
	elif o.state == Footballer.State.ACTION and not o.act_lock_ball:
		var lim := 2.6 if o.act_kind == "receive" else 1.6
		if dh > lim:
			o.release_ball()
	elif dh > 5.0:
		o.release_ball()


## fast balls hitting a player's body deflect off it (blocked shots / passes):
## the ball bounces off the legs / body, physically (see Ball.collide_body)
func _update_blocks() -> void:
	if ball.owner_player != null:
		return
	var v := ball.vel
	var spd := v.length()
	if spd < 8.5 or ball.position.y > 1.9:
		return
	var b := ball.position
	for p in m.players:
		if p == ball.last_touch and now() - ball.last_kick_time < 0.3:
			continue
		if p.state == Footballer.State.DOWN:
			continue
		if p.keeper and p.state == Footballer.State.ACTION and p.act_kind == "save":
			continue  # diving keeper: handled by the save logic
		if b.y < 0.72 and _can_claim(p) and now() - ball.last_kick_time > 0.1:
			continue  # he can control it: handled by the claim logic
		if p.state == Footballer.State.ACTION and not p.act_contact_done and p.act_kind in KICK_KINDS:
			continue  # he is already playing the ball: the contact callback decides
		if body_block(p):
			return


## the ball against a player's body (legs below the knee are a little wider
## than the trunk): bounces off him; true if it hit him
func body_block(p: Footballer, e := 0.32) -> bool:
	var low := ball.position.y < 0.5
	if not ball.collide_body(p.position, 0.36 if low else 0.3, 1.9, p.vel, e):
		return false
	# off a boot or a shin the ball often pops up
	if low:
		ball.vel.y += randf_range(0.0, 2.2)
	ball.touch(p)
	ball.last_kick_time = now()
	block_claim(p, 0.15)
	m.on_ball_touched(p, false, "block")
	return true


func _update_claims() -> void:
	var b := ball.position
	if b.y > 2.6:
		return
	# a ball that has just been struck cannot be collected yet (only charged down)
	if now() - ball.last_kick_time < 0.1 and ball.vel.length() > 6.0:
		return
	var best = null
	var best_score := -INF
	var best_hands := false
	for p in m.players:
		if not _can_claim(p):
			continue
		var hands: bool = p.keeper and keeper_may_handle(p)
		var reach: float = 0.55 + 0.15 * p.agility
		var max_h := 0.72
		if hands:
			reach = 0.8 + 0.35 * p.keeping
			max_h = 2.45
		var foot: Vector3 = p.position + p.forward() * 0.28
		var dh := Vector2(b.x - foot.x, b.z - foot.z).length()
		if dh > reach or b.y > max_h:
			continue
		var score: float = (1.0 - dh / reach) + 0.2 * p.physical + 0.2 * maxf(p.dribbling, p.defending) + randf() * 0.35
		if hands:
			score += 0.8
		if p.controlled:
			score += 0.1
		if score > best_score:
			best_score = score
			best = p
			best_hands = hands
	if best == null:
		return
	if best_hands:
		var spd := ball.vel.length()
		if spd < 14.0 + 10.0 * best.keeping:
			keeper_catch(best)
		else:
			parry(best, ball.position)
		return
	# cutting out an opponent's pass is not automatic: a fast ball at the edge of
	# the player's reach often gets past him (or just clips his boot)
	var lt = ball.last_touch
	var gspd := ball.ground_speed()
	if lt != null and lt.team != best.team and gspd > 6.5 and now() - ball.last_kick_time < 4.0:
		var foot: Vector3 = best.position + best.forward() * 0.28
		var reach: float = 0.55 + 0.15 * best.agility
		var dh := Vector2(b.x - foot.x, b.z - foot.z).length()
		var chance := clampf(1.05 - (dh / reach) * 0.55 - maxf(gspd - 7.0, 0.0) * 0.035 + 0.2 * (best.defending - 0.5) + 0.1 * (best.agility - 0.5), 0.3, 0.97)
		if randf() > chance:
			block_claim(best, 0.35)
			if randf() < 0.45:
				# a touch that only deflects the ball
				var v := ball.vel.rotated(Vector3.UP, randf_range(-0.6, 0.6)) * randf_range(0.45, 0.8)
				v.y = randf_range(0.0, 1.5)
				ball.kick(v, ball.spin * 0.3, best)
				m.on_ball_touched(best, false, "deflection")
			return
	claim(best, default_touch_dir(best))


## an opponent standing where a loosely dribbled ball rolls can nick it
func _update_steals() -> void:
	var o = ball.owner_player
	if o == null or o.state == Footballer.State.ACTION:
		return
	var b := ball.position
	if b.y > 0.6:
		return
	var d_owner := _flat(b - o.position).length()
	if d_owner < 0.7:
		return
	for p in m.players:
		if p.team == o.team or not _can_claim(p):
			continue
		var foot: Vector3 = p.position + p.forward() * 0.28
		var d := Vector2(b.x - foot.x, b.z - foot.z).length()
		if d < 0.55 and d < d_owner - 0.15:
			var chance := clampf(0.12 + 0.35 * p.defending - 0.2 * o.dribbling, 0.04, 0.5)
			if randf() < chance:
				m.stats[p.team]["tackles"] += 1
				claim(p, default_touch_dir(p))
				m.match_event.emit("interception", {"player": p, "victim": o})
				return


func _can_claim(p: Footballer) -> bool:
	if p.sent_off or is_blocked(p):
		return false
	if p.state == Footballer.State.MOVE:
		return true
	# late in an action (recovery frames) the player can already collect the ball
	return p.state == Footballer.State.ACTION and p.act_contact_done and p.act_time >= p.act_cancel_after and not p.act_down_after


## Law 12: a goalkeeper may handle the ball only inside his own penalty area
## (the ball there, at `at` if given, and himself), and not from a team-mate's
## deliberate kick back to him
func keeper_may_handle(k: Footballer, at := Vector3.INF) -> bool:
	if not k.keeper:
		return false
	var side: int = -m.teams[k.team].attack_dir
	var bp := ball.position if at == Vector3.INF else at
	if not _in_own_area(bp, side, Ball.RADIUS * 0.5) or not _in_own_area(k.position, side, 0.35):
		return false
	# back-pass rule
	var lt = ball.last_touch
	if lt != null and lt != k and lt.team == k.team:
		var lp: Dictionary = m.last_play
		if lp.get("player") == lt and lp.get("kind", "") != "header" and lp.get("kind", "") != "block":
			return false
	return true


## inside the penalty area at goal `side` (lines included, `margin` metres of
## tolerance); behind the goal line only within the goal mouth (saves on the line)
static func _in_own_area(p: Vector3, side: int, margin: float) -> bool:
	var depth := (p.x - Pitch.HALF_LENGTH * side) * -side
	if depth < 0.0:
		return depth > -1.5 and absf(p.z) < Pitch.GOAL_HALF_WIDTH + 0.5
	return absf(p.z) <= Pitch.PENALTY_AREA_HALF_WIDTH + margin and depth <= Pitch.PENALTY_AREA_DEPTH + margin


func default_touch_dir(p: Footballer) -> Vector3:
	if p.controlled and m.human != null:
		var hd: Vector3 = m.human.touch_dir(p)
		if hd != Vector3.ZERO:
			return hd
	var t: Team = m.teams[p.team]
	var fwd := Vector3(t.attack_dir, 0.0, 0.0)
	var away := Vector3.ZERO
	var nearest := INF
	for o in t.opponent.players:
		var d: float = o.position.distance_to(p.position)
		if d < nearest:
			nearest = d
			away = _flat(p.position - o.position).normalized()
	var w := clampf(1.0 - (nearest - 1.5) / 5.0, 0.0, 1.0)
	var dir := fwd * (1.0 - w) + away * (w * 1.2)
	if p.speed() > 2.5:
		dir = dir.normalized().lerp(p.vel.normalized(), 0.5)
	# don't take the first touch out of play
	var ahead := p.position + dir.normalized() * 3.0
	if not Pitch.in_pitch(ahead, -1.0):
		dir = _flat(-p.position).normalized() * 0.5 + fwd * 0.5
	return dir.normalized() if dir.length() > 1e-3 else fwd


func claim(p: Footballer, dir: Vector3) -> void:
	var rel_speed := (ball.vel - p.vel).length()
	if rel_speed > 17.0 and not p.keeper:
		var chance := clampf((rel_speed - 17.0) / 15.0, 0.0, 0.6) * (1.3 - p.dribbling)
		if randf() < chance:
			_deflect_off(p, 0.35)
			return
	var quality := clampf(0.55 + 0.45 * p.dribbling - maxf(0.0, rel_speed - 12.0) * 0.03, 0.2, 1.0)
	var prev = ball.owner_player
	p.take_ball(dir, quality)
	_block_until.erase(p)
	m.on_claim(p, prev)


func keeper_catch(k: Footballer) -> void:
	if not keeper_may_handle(k):
		# outside his area: he can only play it like an outfield player
		if not body_block(k, 0.15):
			claim(k, default_touch_dir(k))
		return
	ball.owner_player = k
	ball.held = true
	ball.vel = Vector3.ZERO
	ball.spin = Vector3.ZERO
	ball.touch(k)
	m.on_claim(k, null)
	m.match_event.emit("keeper_catch", {"player": k})


func _deflect_off(p: Footballer, keep: float) -> void:
	var v := ball.vel
	var out := -v * keep
	out = out.rotated(Vector3.UP, randf_range(-1.0, 1.0))
	out.y = randf_range(0.5, 2.5)
	ball.kick(out, Vector3.ZERO, p)
	block_claim(p, 0.25)
	m.on_ball_touched(p, true, "heavy_touch")


func parry(k: Footballer, at: Vector3) -> void:
	if not keeper_may_handle(k, at):
		body_block(k)
		return
	var t: Team = m.teams[k.team]
	var away := Vector3(float(t.attack_dir), 0.0, 0.0)
	var side := signf(at.z + randf_range(-0.5, 0.5))
	var dir := (away * randf_range(0.4, 1.0) + Vector3(0.0, 0.0, side) * randf_range(0.6, 1.2)).normalized()
	# shots near the posts are often turned round the post / over: a corner
	if absf(at.z) > 1.6 and randf() < 0.5:
		dir = (-away * randf_range(0.5, 0.9) + Vector3(0.0, 0.0, side) * randf_range(0.7, 1.0)).normalized()
	var spd := ball.vel.length() * randf_range(0.22, 0.4) + 2.0
	var out := dir * spd
	out.y = randf_range(1.5, 5.0)
	ball.kick(out, Vector3.ZERO, k)
	block_claim(k, 0.4)
	m.on_ball_touched(k, false, "save")


func pressure_on(p: Footballer, radius := 6.0) -> float:
	var t: Team = m.teams[p.team]
	var nearest := INF
	for o in t.opponent.players:
		nearest = minf(nearest, o.position.distance_to(p.position))
	return clampf(1.0 - (nearest - 1.2) / radius, 0.0, 1.0)


# =====================================================================
# contact planning (clip whose contact frame meets the ball)
# =====================================================================

## Picks a clip of the given types whose contact point can be warped onto the ball's
## predicted path. opts: max_t, max_warp, include, exclude, min_h, max_h, h_tol,
## speed (playback), lin_vel (Vector3: predict linearly with this velocity instead of
## simulating), max_travel (how far the clip may carry him before the contact),
## max_speed_diff (clip entry speed vs his speed). Returns {clip, t, point, yaw, warp} or {}.
func plan_contact(p: Footballer, types: Array, opts := {}) -> Dictionary:
	var max_t: float = opts.get("max_t", 0.8)
	var max_warp: float = opts.get("max_warp", 1.0)
	var include: Array = opts.get("include", [])
	var exclude: Array = opts.get("exclude", ["lastditch", "throw", "bicycle", "zidane", "headerdive", "special"])
	var min_h: float = opts.get("min_h", -1.0)
	var max_h: float = opts.get("max_h", 99.0)
	var h_tol: float = opts.get("h_tol", 0.35)
	var play_speed: float = opts.get("speed", 1.0)
	var max_travel: float = opts.get("max_travel", INF)
	var max_sdiff: float = opts.get("max_speed_diff", INF)
	var lin: bool = opts.has("lin_vel")
	var lin_vel: Vector3 = opts.get("lin_vel", Vector3.ZERO)
	var path := PackedVector3Array()
	if not lin:
		path = m.ball_path(max_t + 0.1)
	var spd := p.speed()
	var best := {}
	var best_cost := INF
	for ty in types:
		for c: AnimLib.Clip in AnimLib.clips_of(ty):
			if not c.has_contact():
				continue
			var tc := c.contact_time / play_speed
			if tc > max_t:
				continue
			var cy := c.contact_pos.y
			if cy < min_h or cy > max_h:
				continue
			if Vector2(c.contact_pos.x, c.contact_pos.z).length() > max_travel or absf(c.speed_in - spd) > max_sdiff:
				continue
			var nm := String(c.name)
			var skip := false
			for e in exclude:
				if nm.find(e) >= 0:
					skip = true
					break
			if skip:
				continue
			if include.size() > 0:
				var ok := false
				for inc in include:
					if nm.find(inc) >= 0:
						ok = true
						break
				if not ok:
					continue
			var bp: Vector3
			if lin:
				bp = ball.position + lin_vel * tc
			else:
				bp = _path_at(path, tc)
			if absf(bp.y - cy) > h_tol:
				continue
			var rel := p.to_local_dir(_flat(bp - p.position))
			var yaw := 0.0
			var cp_len := Vector2(c.contact_pos.x, c.contact_pos.z).length()
			if cp_len > 0.25 and Vector2(rel.x, rel.z).length() > 0.25:
				yaw = clampf(angle_difference(atan2(c.contact_pos.x, c.contact_pos.z), atan2(rel.x, rel.z)), -0.9, 0.9)
			var cpw := p.position + Basis(Vector3.UP, p.facing + yaw) * Vector3(c.contact_pos.x, 0.0, c.contact_pos.z)
			var warp := _flat(bp - cpw).length()
			if warp > max_warp:
				continue
			var cost := warp * 1.6 + absf(bp.y - cy) * 2.0 + absf(c.speed_in - spd) * 0.22 + tc * 0.7 + absf(yaw) * 0.35 + randf() * 0.05
			if cost < best_cost:
				best_cost = cost
				best = {"clip": c, "t": tc, "point": bp, "yaw": yaw, "warp": warp}
	return best


func _path_at(path: PackedVector3Array, t: float) -> Vector3:
	if path.size() == 0:
		return ball.position
	var f := t / Match.PATH_DT
	var i := int(floor(f))
	if i >= path.size() - 1:
		return path[path.size() - 1]
	return path[i].lerp(path[i + 1], f - float(i))


# =====================================================================
# kicks
# =====================================================================

func can_kick(p: Footballer) -> bool:
	if not p.can_act() or p.sent_off:
		return false
	if ball.held:
		return ball.owner_player == p
	if p.has_ball():
		return true
	var b := ball.position
	var d := Vector2(b.x - p.position.x, b.z - p.position.z).length()
	return d < 1.7 and b.y < 0.9


func _pick_kick_clip(p: Footballer, types: Array, dir: Vector3, extra := {}) -> AnimLib.Clip:
	var b := ball.position
	var opts := {"types": types, "exclude": GROUND_EXCLUDE, "max_contact": 0.42, "ball_vel": p.to_local_dir(_flat(ball.vel)), "height": 0.11, "height_tol": 0.3}
	opts.merge(extra, true)
	var c: AnimLib.Clip = null
	if p.controlled and not extra.has("max_contact"):
		# the human's kicks: prefer animations that strike the ball early
		var quick := opts.duplicate()
		quick["max_contact"] = 0.3
		c = AnimLib.pick("", p.speed(), p.to_local_dir(dir), p.to_local_dir(_flat(b - p.position)), quick)
	if c == null:
		c = AnimLib.pick("", p.speed(), p.to_local_dir(dir), p.to_local_dir(_flat(b - p.position)), opts)
	if c == null:
		opts["max_contact"] = 0.7
		c = AnimLib.pick("", p.speed(), p.to_local_dir(dir), p.to_local_dir(_flat(b - p.position)), opts)
	return c


func _start_kick(p: Footballer, clip: AnimLib.Clip, dir: Vector3, spd: float, cb: Callable, kind: String) -> void:
	if p.controlled:
		spd *= 1.25  # snappier response to the player's input
	var t_c := clip.contact_time / spd
	var bp := ball.position + _flat(ball.vel) * t_c
	if ball.position.y > 0.3 and not ball.held:
		bp = _path_at(m.ball_path(t_c + 0.1), t_c)
	p.play_action(clip, {"yaw_target": atan2(dir.x, dir.z), "warp_to": bp, "max_warp": 1.1, "speed": spd,
		"lock_ball": p.has_ball() and not ball.held, "kind": kind, "on_contact": cb, "blend": 0.1})


func _ball_at_contact(pl: Footballer, tol := 0.95) -> bool:
	if ball.held:
		return ball.owner_player == pl
	if ball.owner_player != null and ball.owner_player != pl:
		return false
	var cw := pl.contact_world()
	var dh := _flat(ball.position - cw).length()
	return dh < tol and absf(ball.position.y - cw.y) < 0.6


func _dir_mismatch(pl: Footballer, dir: Vector3) -> float:
	var c := pl.act_clip
	if c == null or c.ball_dir == Vector3.ZERO:
		return 0.0
	var out_yaw := pl.act_psi + pl.act_yaw_extra + c.ball_dir_angle
	return absf(angle_difference(out_yaw, atan2(dir.x, dir.z)))


static func apply_error(v: Vector3, yaw_sd: float, pitch_sd: float, speed_sd: float) -> Vector3:
	var h := Vector3(v.x, 0.0, v.z)
	var hs := h.length()
	if hs < 1e-3:
		return v
	var dir := (h / hs).rotated(Vector3.UP, randfn(0.0, yaw_sd))
	var elev := atan2(v.y, hs) + randfn(0.0, pitch_sd)
	var s := v.length() * maxf(0.5, 1.0 + randfn(0.0, speed_sd))
	return dir * (cos(elev) * s) + Vector3.UP * (sin(elev) * s)


## pace (m/s) a pass played to a team-mate's feet should still have when it gets
## to him, over `dist` metres: firm enough not to be cut out, soft enough to control
static func pass_arrive(dist: float) -> float:
	return clampf(4.5 + 0.09 * dist, 4.5, 8.5)


## Pass family. kind: pass | through | lob | lob_low | through_lob | through_lob_low |
## cross | clear | throw_in | throw | punt
## `exact`: the target is exactly where the ball is meant to go (the human's
## manual aim); otherwise a pass to a moving receiver is led into his path.
func pass_ball(p: Footballer, receiver, target: Vector3, kind: String, power: float, exact := false) -> bool:
	if not can_kick(p):
		return false
	var b := ball.position
	var dir := _flat(target - b)
	if dir.length() < 0.3:
		dir = p.forward()
	dir = dir.normalized()
	var clip: AnimLib.Clip = null
	var spd := 1.15
	if kind == "throw_in":
		clip = AnimLib.clip(&"gf_pass_idle_special_000_throw")
		spd = 1.0
	elif kind == "throw":
		clip = AnimLib.clip(&"gf_highpass_idle_special_000_throw")
		spd = 1.0
	elif kind == "punt":
		clip = AnimLib.clip(&"gf_highpass_idle_000_long")
		spd = 1.1
	else:
		var high := kind in AIR_PASSES
		clip = _pick_kick_clip(p, ["highpass"] if high else ["shortpass"], dir)
		if clip == null:
			clip = _pick_kick_clip(p, ["shortpass", "highpass", "shot"], dir)
		spd = 1.15 if not high else 1.08
	if clip == null:
		return false
	var ctx := {"receiver": receiver, "target": target, "kind": kind, "power": power, "dir": dir, "exact": exact}
	if kind in ["throw_in", "throw"]:
		var yaw := atan2(dir.x, dir.z)
		p.play_action(clip, {"yaw_extra": angle_difference(p.facing, yaw), "speed": spd, "kind": kind,
			"on_contact": func(pl): _pass_contact(pl, ctx), "blend": 0.08})
	else:
		_start_kick(p, clip, dir, spd, func(pl): _pass_contact(pl, ctx), kind)
	m.on_kick_started(p, kind, receiver, target)
	return true


func _pass_contact(pl: Footballer, ctx: Dictionary) -> void:
	if not _ball_at_contact(pl):
		m.match_event.emit("miskick", {"player": pl})
		return
	var kind: String = ctx["kind"]
	var power: float = ctx["power"]
	var receiver = ctx["receiver"]
	var target: Vector3 = ctx["target"]
	var b := ball.position
	if ball.held:
		ball.held = false
		ball.owner_player = null
		b = pl.contact_world()
		b.y = maxf(b.y, Ball.RADIUS)
		ball.position = b
	var exact: bool = ctx.get("exact", false)
	if receiver != null and is_instance_valid(receiver) and kind == "pass" and not exact:
		var arrive0 := lerpf(5.0, 10.0, power)
		target = KickSolver.lead_target(b, receiver.position, receiver.vel, arrive0, 0.55)[0]
	var dir := _flat(target - b)
	var dist := dir.length()
	dir = dir / maxf(dist, 1e-3)
	var vel := Vector3.ZERO
	var spin := Vector3.ZERO
	var press := pressure_on(pl)
	var skill := pl.passing
	var mism := _dir_mismatch(pl, dir)
	var yaw_sd := 0.008 + (1.0 - skill) * 0.045 + press * 0.02 + mism * 0.06
	var pitch_sd := 0.0
	var speed_sd := 0.02 + (1.0 - skill) * 0.05
	match kind:
		"pass":
			var res := KickSolver.ground_pass(b, target, pass_arrive(dist) if exact else lerpf(5.0, 10.0, power))
			vel = res[0]
			spin = res[1]
		"through":
			var res2 := KickSolver.ground_pass(b, target, (3.4 + 0.025 * dist) if exact else lerpf(3.0, 7.0, power))
			vel = res2[0]
			spin = res2[1]
			yaw_sd *= 1.2
		"lob", "through_lob":
			# lofted pass / lofted ("fly") through ball: high, with backspin
			var elev := deg_to_rad(lerpf(30.0, 44.0, clampf(1.0 - dist / 55.0, 0.0, 1.0)))
			if kind == "through_lob":
				elev = deg_to_rad(lerpf(28.0, 38.0, clampf(1.0 - dist / 50.0, 0.0, 1.0)))
			spin = -Vector3(dir.z, 0.0, -dir.x) * 18.0
			vel = KickSolver.lob_to(b, target, elev, spin, 0.4)
			pitch_sd = 0.03 + (1.0 - skill) * 0.04
			speed_sd *= 1.4
		"lob_low", "through_lob_low":
			# driven ("stunning") version: lower and faster, harder to cut out
			var elev_l := deg_to_rad(lerpf(21.0, 14.0, clampf(dist / 45.0, 0.0, 1.0)))
			spin = -Vector3(dir.z, 0.0, -dir.x) * 10.0
			vel = KickSolver.lob_to(b, target, elev_l, spin, 0.4)
			pitch_sd = 0.025 + (1.0 - skill) * 0.035
			yaw_sd *= 1.15
			speed_sd *= 1.3
		"cross":
			var elev2 := deg_to_rad(lerpf(26.0, 17.0, power))
			var curl := 14.0 * (1.0 if randf() < 0.5 else -1.0)
			spin = Vector3.UP * curl - Vector3(dir.z, 0.0, -dir.x) * 8.0
			vel = KickSolver.lob_to(b, target, elev2, spin, 1.3)
			yaw_sd += 0.02
			pitch_sd = 0.03 + (1.0 - skill) * 0.04
		"clear":
			var elev3 := deg_to_rad(randf_range(30.0, 42.0))
			vel = KickSolver.lob_to(b, target, elev3, Vector3.ZERO, 0.11)
			if vel.length() > 30.0:
				vel = vel.normalized() * 30.0
			yaw_sd += 0.12
			pitch_sd = 0.08
		"throw_in":
			var elev4 := deg_to_rad(lerpf(14.0, 28.0, clampf(dist / 25.0, 0.0, 1.0)))
			vel = KickSolver.lob_to(b, target, elev4, Vector3.ZERO, 0.8)
			if vel.length() > 17.0:
				vel = vel.normalized() * 17.0
			yaw_sd = 0.02 + (1.0 - skill) * 0.03
		"throw":
			var elev5 := deg_to_rad(10.0)
			vel = KickSolver.lob_to(b, target, elev5, Vector3.ZERO, 0.3)
			if vel.length() > 20.0:
				vel = vel.normalized() * 20.0
			yaw_sd = 0.02
		"punt":
			var elev6 := deg_to_rad(randf_range(33.0, 40.0))
			vel = KickSolver.lob_to(b, target, elev6, -Vector3(dir.z, 0.0, -dir.x) * 6.0, 0.11)
			yaw_sd = 0.06
			pitch_sd = 0.04
	vel = apply_error(vel, yaw_sd, pitch_sd, speed_sd)
	ball.kick(vel, spin, pl)
	block_claim(pl, 1.0 if kind == "throw_in" else BLOCK_AFTER_KICK)
	if kind != "clear":
		# whoever the ball is really going to (it may not be exactly where it
		# was aimed): he is the receiver from the moment it leaves the foot
		receiver = receiver_on_path(pl, receiver)
	m.on_ball_played(pl, kind, receiver, target)


## the team-mate who gets to the ball first along its predicted path; the
## intended receiver keeps it unless another is clearly quicker
func receiver_on_path(pl: Footballer, intended) -> Footballer:
	var path: PackedVector3Array = m.ball_path(4.0)
	var best: Footballer = null
	var best_t := INF
	for q: Footballer in m.teams[pl.team].players:
		if q == pl or q.sent_off:
			continue
		var t := _reach_time(q, path)
		if q == intended:
			t -= 0.5
		if q.keeper:
			t += 0.5
		if t < best_t:
			best_t = t
			best = q
	return best


## first time (s) the player can be where the ball is along `path`
func _reach_time(q: Footballer, path: PackedVector3Array) -> float:
	var reach_h := 2.6 if q.keeper else 2.3
	var i := 0
	while i < path.size():
		var bp := path[i]
		var t := i * Match.PATH_DT
		if bp.y < reach_h and q.time_to_reach(bp) <= t + 0.05:
			return t
		i += 3
	return path.size() * Match.PATH_DT + q.time_to_reach(path[path.size() - 1])


## Shot towards `target` (a point in the goal mouth). power 0..1, finesse = curled,
## chip = lifted over the keeper (dropping under the bar)
func shoot(p: Footballer, target: Vector3, power: float, finesse := false, chip := false) -> bool:
	if not can_kick(p):
		return false
	var b := ball.position
	var dir := _flat(target - b).normalized()
	var clip: AnimLib.Clip = null
	if b.y > 0.45 and not p.has_ball():
		clip = _pick_kick_clip(p, ["shot", "shortpass"], dir, {"exclude": ["lastditch", "throw", "bicycle", "headerdive", "special"], "height": b.y, "height_tol": 0.45, "max_contact": 0.5})
	if clip == null:
		clip = _pick_kick_clip(p, ["shot"], dir)
	if clip == null:
		clip = _pick_kick_clip(p, ["shortpass", "highpass"], dir)
	if clip == null:
		return false
	var ctx := {"target": target, "power": power, "finesse": finesse, "chip": chip}
	_start_kick(p, clip, dir, 1.12, func(pl): _shot_contact(pl, ctx), "shot")
	m.on_kick_started(p, "shot", null, target)
	return true


func _shot_contact(pl: Footballer, ctx: Dictionary) -> void:
	if not _ball_at_contact(pl):
		m.match_event.emit("miskick", {"player": pl})
		return
	var b := ball.position
	var power: float = ctx["power"]
	var target: Vector3 = ctx["target"]
	var finesse: bool = ctx["finesse"]
	var dirh := _flat(target - b).normalized()
	if ctx.get("chip", false):
		_chip_contact(pl, b, target, power)
		return
	var speed := lerpf(14.0, 30.0, power) * (0.8 + 0.25 * pl.shot_power)
	var spin := Vector3.ZERO
	if finesse:
		speed *= 0.8
		var t: Team = m.teams[pl.team]
		var to_c := _flat(t.opp_goal() - b)
		var to_t := _flat(target - b)
		var cr := to_c.x * to_t.z - to_c.z * to_t.x
		# curl towards the side the target lies on (ball starts outside, bends in)
		spin = Vector3.UP * (-signf(cr) * 38.0 if absf(cr) > 1e-3 else 30.0)
	else:
		spin = Vector3(dirh.z, 0.0, -dirh.x) * speed * 0.9
	var vel := KickSolver.aim_through(b, target, speed, spin)
	var press := pressure_on(pl)
	var mism := _dir_mismatch(pl, dirh)
	var yaw_sd := 0.012 + (1.0 - pl.shooting) * 0.05 + press * 0.025 + clampf(pl.speed() / 8.0, 0.0, 1.0) * 0.012 + mism * 0.07
	var pitch_sd := 0.01 + (1.0 - pl.shooting) * 0.03
	if power > 0.82:
		pitch_sd += (power - 0.82) * 0.3
		vel = vel.rotated(Vector3(dirh.z, 0.0, -dirh.x), -(power - 0.82) * randf_range(0.0, 0.35))
	if b.y > 0.4:
		yaw_sd += 0.03
		pitch_sd += 0.05
	vel = apply_error(vel, yaw_sd, pitch_sd, 0.04)
	ball.kick(vel, spin, pl)
	block_claim(pl)
	m.on_ball_played(pl, "shot", null, target)


## chip shot: scooped up with backspin so that it drops under the bar behind
## the keeper; the more power, the deeper it is aimed (and the higher it goes)
func _chip_contact(pl: Footballer, b: Vector3, target: Vector3, power: float) -> void:
	var dist := _flat(target - b).length()
	var elev := deg_to_rad(lerpf(36.0, 48.0, clampf(1.0 - dist / 30.0, 0.0, 1.0)))
	var dirh := _flat(target - b).normalized()
	var spin := -Vector3(dirh.z, 0.0, -dirh.x) * 25.0
	var aim := Vector3(target.x, 0.0, target.z)
	var vel := KickSolver.lob_to(b, aim, elev, spin, lerpf(1.2, 1.9, power))
	var press := pressure_on(pl)
	vel = apply_error(vel, 0.02 + (1.0 - pl.shooting) * 0.05 + press * 0.02, 0.03 + (1.0 - pl.shooting) * 0.04, 0.05)
	ball.kick(vel, spin, pl)
	block_claim(pl)
	m.on_ball_played(pl, "shot", null, target)


## Header: kind = shot | pass | clear
func header(p: Footballer, kind: String, target: Vector3, power: float) -> bool:
	if not p.can_act() or ball.owner_player != null or ball.held:
		return false
	var plan := plan_contact(p, ["shortpass", "shot", "interfere"], {"include": ["header"], "min_h": 1.3, "max_t": 0.75, "max_warp": 1.5, "h_tol": 0.4, "exclude": ["headerdive"]})
	if plan.is_empty():
		return false
	var clip: AnimLib.Clip = plan["clip"]
	var ctx := {"kind": kind, "target": target, "power": power}
	var opts := {"warp_to": plan["point"], "max_warp": 1.6, "kind": "header", "blend": 0.1,
		"on_contact": func(pl): _header_contact(pl, ctx)}
	if clip.ball_dir != Vector3.ZERO:
		var d := _flat(target - p.position)
		opts["yaw_target"] = atan2(d.x, d.z)
	else:
		opts["yaw_extra"] = plan["yaw"]
	p.play_action(clip, opts)
	return true


func _header_contact(pl: Footballer, ctx: Dictionary) -> void:
	if ball.owner_player != null or ball.held:
		return
	var cw := pl.contact_world()
	if ball.position.distance_to(cw) > 0.75:
		return
	var b := ball.position
	var kind: String = ctx["kind"]
	var target: Vector3 = ctx["target"]
	var power: float = ctx["power"]
	var vel: Vector3
	var incoming := ball.vel.length()
	match kind:
		"shot":
			var spd := lerpf(10.0, 17.0, power) + incoming * 0.15 + pl.physical * 2.0
			vel = KickSolver.aim_through(b, target, spd, Vector3.ZERO)
			vel = apply_error(vel, 0.04 + (1.0 - pl.shooting) * 0.06, 0.05, 0.06)
		"clear":
			var d := _flat(target - b).normalized()
			vel = d * randf_range(12.0, 17.0) + Vector3.UP * randf_range(6.0, 10.0)
			vel = apply_error(vel, 0.15, 0.08, 0.1)
		_:
			# a header pass is nodded down / flat towards a team-mate
			var dist := _flat(target - b).length()
			var elev := deg_to_rad(randf_range(-4.0, 6.0) if dist < 14.0 else randf_range(8.0, 20.0))
			vel = KickSolver.lob_to(b, target, elev, Vector3.ZERO, 0.11)
			if vel.length() > 15.0 or dist > 26.0:
				vel = vel.normalized() * minf(vel.length(), 15.0)
			vel = apply_error(vel, 0.05 + (1.0 - pl.passing) * 0.06, 0.04, 0.08)
	ball.kick(vel, Vector3.ZERO, pl)
	block_claim(pl)
	var recv = null
	if kind == "pass":
		var bd := 6.0
		for q in m.teams[pl.team].players:
			if q != pl and q.position.distance_to(target) < bd:
				bd = q.position.distance_to(target)
				recv = q
	var played_kind := "header_shot" if kind == "shot" else ("clear" if kind == "clear" else "header")
	m.on_ball_played(pl, played_kind, recv, target)


## First touch with a trap / control animation for a ball arriving at the player.
func try_receive(p: Footballer, first_dir := Vector3.ZERO) -> bool:
	if p.state != Footballer.State.MOVE or ball.owner_player != null or ball.held or is_blocked(p):
		return false
	var rel := _flat(ball.position - p.position)
	var dist := rel.length()
	if dist > 10.0:
		return false
	var closing := -rel.normalized().dot(_flat(ball.vel)) if dist > 0.01 else 0.0
	var high := ball.position.y > 0.5 or ball.vel.y > 1.0
	if closing < 2.5 and not high:
		return false
	var types := ["trap", "ballcontrol"]
	# the ball comes to him: a standing player takes it with a standing control
	# (no lunging run at it); moving, he may use a stride into the ball
	var spd := p.speed()
	var plan := plan_contact(p, types, {"max_t": 0.6, "max_warp": 0.75, "h_tol": 0.3, "exclude": ["lastditch", "special"],
		"max_travel": 0.7 + 0.3 * spd, "max_speed_diff": 1.6 + 0.5 * spd})
	if plan.is_empty():
		return false
	var clip: AnimLib.Clip = plan["clip"]
	var dir := first_dir
	p.play_action(clip, {"warp_to": plan["point"], "yaw_extra": plan["yaw"], "max_warp": 0.9, "kind": "receive", "blend": 0.12,
		"cancel": clip.contact_time + 0.1, "on_contact": func(pl): _receive_contact(pl, dir)})
	return true


func _receive_contact(pl: Footballer, dir: Vector3) -> void:
	if ball.owner_player != null or ball.held or pl.sent_off:
		return
	var cw := pl.contact_world()
	var dh := _flat(ball.position - cw).length()
	if dh < 0.8 and absf(ball.position.y - cw.y) < 0.55:
		claim(pl, dir if dir != Vector3.ZERO else default_touch_dir(pl))


# =====================================================================
# tackles
# =====================================================================

func tackle(p: Footballer, slide: bool) -> bool:
	if not p.can_act() or p.sent_off:
		return false
	var carrier = ball.owner_player
	if carrier != null and carrier.team == p.team:
		return false
	var b := ball.position
	var bv: Vector3 = _flat(carrier.vel) if carrier != null else _flat(ball.vel)
	var types := ["sliding"] if slide else ["interfere"]
	var plan := plan_contact(p, types, {"max_t": 0.45, "max_warp": 1.6 if slide else 1.0, "h_tol": 0.3, "lin_vel": bv,
		"exclude": ["header", "lastditch"]})
	var clip: AnimLib.Clip
	var opts := {"kind": "slide" if slide else "tackle", "blend": 0.08}
	if plan.is_empty():
		# lunge towards the ball anyway (likely a miss)
		var dirl := p.to_local_dir(_flat(b - p.position))
		clip = AnimLib.pick("", p.speed(), dirl, dirl, {"types": types, "exclude": ["header", "lastditch"], "max_contact": 0.45})
		if clip == null:
			return false
		var d := _flat(b - p.position)
		opts["yaw_target"] = atan2(d.x, d.z)
		opts["yaw_extra"] = clampf(angle_difference(p.facing, atan2(d.x, d.z)), -0.8, 0.8)
	else:
		clip = plan["clip"]
		opts["warp_to"] = plan["point"]
		opts["max_warp"] = 1.8 if slide else 1.1
		opts["yaw_extra"] = plan["yaw"]
		if clip.ball_dir != Vector3.ZERO:
			var d2 := _flat(plan["point"] - p.position)
			opts["yaw_target"] = atan2(d2.x, d2.z)
	var approach := p.vel
	opts["on_contact"] = func(pl): _tackle_contact(pl, slide, carrier, approach)
	p.play_action(clip, opts)
	m.match_event.emit("tackle_attempt", {"player": p, "slide": slide})
	return true


func _tackle_contact(pl: Footballer, slide: bool, carrier, approach: Vector3) -> void:
	var cw := pl.contact_world()
	var b := ball.position
	var dball := _flat(b - cw).length()
	var victim = null
	if ball.owner_player != null and ball.owner_player.team != pl.team:
		victim = ball.owner_player
	elif carrier != null and is_instance_valid(carrier) and carrier.team != pl.team and _flat(carrier.position - cw).length() < 1.4:
		victim = carrier
	var reach := 0.5 + 0.25 * pl.defending + (0.2 if slide else 0.0)
	var won := false
	if dball < reach and b.y < 0.6:
		var dribble: float = victim.dribbling if victim != null else 0.4
		var win_p := clampf(0.55 + 0.45 * (pl.defending - dribble) + (0.12 if slide else 0.0), 0.15, 0.95)
		if victim == null or randf() < win_p:
			won = true
			if victim != null:
				victim.release_ball()
			var fwd := pl.forward()
			if slide or randf() < 0.5:
				var out := fwd.rotated(Vector3.UP, randf_range(-0.7, 0.7)) * randf_range(4.0, 9.0)
				out.y = randf_range(0.0, 1.5)
				ball.kick(out, Vector3.ZERO, pl)
				block_claim(pl, 0.2)
				m.on_ball_touched(pl, true, "tackle")
			else:
				# poke the ball just ahead of the tackler: he will collect it
				var out2 := fwd * randf_range(1.8, 3.2)
				ball.kick(out2, Vector3.ZERO, pl)
				m.on_ball_touched(pl, true, "tackle")
			m.stats[pl.team]["tackles"] += 1
			m.match_event.emit("tackle_won", {"player": pl, "victim": victim})
	if victim == null:
		return
	var dvict := _flat(victim.position - cw).length()
	var body_hit := dvict < (0.85 if slide else 0.6)
	if not body_hit:
		return
	# from behind?
	var to_victim := _flat(victim.position - pl.position).normalized()
	var behind: bool = victim.forward().dot(to_victim) > 0.5
	var severity := 0.2 + (0.3 if slide else 0.0) + (0.35 if behind else 0.0) + 0.25 * clampf(approach.length() / 7.0, 0.0, 1.0)
	if won:
		# clean tackle unless clattering through the man from behind
		if behind and slide and randf() < 0.5:
			trip(victim, true)
			m.on_foul(pl, victim, severity)
		else:
			trip(victim, false)
		return
	trip(victim, true)
	m.on_foul(pl, victim, severity)


## stumble / fall animation for a player who has been tackled
func trip(victim: Footballer, fall: bool) -> void:
	if victim.state == Footballer.State.DOWN or victim.sent_off:
		return
	var s := victim.speed()
	var names: Array
	if fall:
		if s > 5.0:
			names = ["gf_trip_trip_t3_sprint_000", "gf_trip_trip_t3_sprint_045", "gf_trip_trip_t2_sprint_side_behind"]
		elif s > 2.5:
			names = ["gf_trip_trip_t3_walk_000_000", "gf_trip_trip_t2_dribble_D135_180bump"]
		else:
			names = ["gf_trip_trip_t2_idle_000_090", "gf_trip_trip_t2_idle_000_180"]
	else:
		if s > 5.0:
			names = ["gf_trip_trip_t1_sprint_000_sidebump", "gf_trip_trip_t1_sprint_000_decel"]
		elif s > 2.5:
			names = ["gf_trip_trip_t1_walk_000_protectfront", "gf_trip_trip_t1_walk_028_D045_sidebump", "gf_trip_trip_t2_dribble_000_accel"]
		else:
			names = ["gf_trip_trip_t1_idle_000_protectfront", "gf_trip_trip_t1_idle_000_protectside", "gf_trip_trip_t1_idle_000_protectback"]
	var nm: String = names[randi() % names.size()]
	if randf() < 0.5 and AnimLib.has_clip(StringName(nm + "_M")):
		nm += "_M"
	var c := AnimLib.clip(StringName(nm))
	if c == null:
		return
	if fall:
		victim.release_ball()
	victim.play_action(c, {"kind": "trip", "blend": 0.06})
