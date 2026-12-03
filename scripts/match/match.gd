class_name Match
extends Node3D
## A football match: builds the scene (stadium, ball, two teams of eleven), steps the
## simulation at a fixed rate (controllers -> players -> ball -> ball/player
## interactions -> laws of the game) and referees it: kick-offs, throw-ins, corners,
## goal kicks, fouls, free kicks, penalties, cards, offside, goals, halves, added time.

signal match_event(kind: String, data: Dictionary)
signal phase_changed(new_phase: int)
signal fade_requested(duration: float)

enum Phase { PRE, PLAYING, STOPPED, SET_PIECE, GOAL, HALF_TIME, FULL_TIME }

const HALF_SECONDS := 45.0 * 60.0
const STOP_DELAY := 1.5
const FADE := 0.4
const PATH_DT := 1.0 / 60.0
const PATH_MIN := 4.6          # seconds predicted at least (the longest any user asks for)
const KEEPER_COLORS := ["2fd158", "f2e21a", "ff7a1a", "1ec8e6", "ff4fa3", "1c1c1c", "8a4dff", "b8f21a"]

var cfg: Dictionary = {}
var stadium: Stadium
var ball: Ball
var teams: Array = []
var team_ai: Array = []
var keeper_ai: KeeperAI
var actions: MatchActions
var set_piece: SetPiece
var human: HumanController = null
var players: Array = []
var sent_off_players: Array = []

var phase := Phase.PRE
var phase_time := 0.0
var half := 1
var clock := 0.0
var clock_scale := 11.25
var added_time := 0.0
var added_announced := false
var kickoff_team := 0
var first_kickoff_team := 0
var restart: Dictionary = {}
var stats: Array = []
var scorers: Array = []
var bookings: Array = []
var offside_snapshot: Dictionary = {}
var offside_team := -1
var last_play: Dictionary = {}
var goal_info: Dictionary = {}
var possession := [0.0, 0.0]
var auto_continue := true
var _prev_ball := Vector3.ZERO
var _path := PackedVector3Array()
var _path_key := -1.0
var _path_len := 0.0
var _fade_sent := false
var _card_shown := false
var _pass_pending: Dictionary = {}
var _break_time := 0.0


# =====================================================================
# setup
# =====================================================================

## cfg keys: home, away (team indices), difficulty 0..3, half_minutes, human_team
## (0 / 1, -1 = AI vs AI), night, quality 0..2, lang "en"/"ar"
func setup(p_cfg: Dictionary) -> void:
	cfg = p_cfg
	AnimLib.ensure_loaded()
	stadium = Stadium.new()
	stadium.name = "Stadium"
	add_child(stadium)
	stadium.build(bool(cfg.get("night", false)), int(cfg.get("quality", 2)))
	if stadium.has_method("build_stands"):
		stadium.build_stands(int(cfg.get("quality", 2)), cfg)
	ball = Ball.make()
	add_child(ball)
	ball.hit_net.connect(_on_hit_net)
	ball.hit_woodwork.connect(_on_woodwork)
	ball.kicked.connect(func(_by, _v): _path_key = -1.0)
	ball.bounced.connect(func(s): match_event.emit("bounce", {"strength": s}))
	var ids := [int(cfg.get("home", 0)), int(cfg.get("away", 1))]
	var kits := choose_kits(ids[0], ids[1])
	var gk := keeper_kits(kits)
	var human_team := int(cfg.get("human_team", 0))
	var lang: String = cfg.get("lang", "en")
	for ti in 2:
		var squad := TeamsDB.build_squad(ids[ti])
		var info: Dictionary = squad["info"]
		var t := Team.new()
		t.index = ti
		t.name = info["ar"] if lang == "ar" else info["en"]
		t.short_name = info["short"]
		t.formation = squad["formation"]
		t.setup_shape()
		t.attack_dir = 1 if ti == 0 else -1
		t.human = ti == human_team
		t.data = squad
		t.color = kits[ti]["shirt_a"]
		t.data["kit"] = kits[ti]
		teams.append(t)
		stats.append(_empty_stats())
	teams[0].opponent = teams[1]
	teams[1].opponent = teams[0]
	_unique_names()
	for ti in 2:
		var t: Team = teams[ti]
		var plist: Array = t.data["players"]
		for slot in plist.size():
			var pd: Dictionary = plist[slot]
			var p := Footballer.new()
			p.name = "P%d_%02d" % [ti, slot]
			add_child(p)
			var kit: Dictionary = gk[ti] if pd["role"] == "GK" else kits[ti]
			p.setup(ti, slot, pd, kit, ball, self)
			if lang == "ar":
				p.display_name = pd.get("name_ar", p.display_name)
			t.players.append(p)
			players.append(p)
	actions = MatchActions.new(self)
	keeper_ai = KeeperAI.new(self)
	set_piece = SetPiece.new(self)
	var diff := int(cfg.get("difficulty", 1))
	for ti in 2:
		var ai := TeamAI.new()
		ai.setup(teams[ti], self, 2 if teams[ti].human else diff)
		team_ai.append(ai)
	if human_team >= 0:
		human = HumanController.new(self, teams[human_team])
	clock_scale = HALF_SECONDS / (maxf(1.0, float(cfg.get("half_minutes", 4))) * 60.0)
	# everybody at the kick-off positions straight away
	set_piece.setup({"type": "kickoff", "team": 0, "pos": Vector3.ZERO})


## no two players on the pitch share a surname (the tag above the controlled
## player must be unambiguous)
func _unique_names() -> void:
	var used := {}
	for pd in teams[0].data["players"]:
		used[pd["name"]] = true
	var free: Array = []
	for e in TeamsDB.LAST:
		if not used.has(e[0]):
			free.append(e)
	for pd in teams[1].data["players"]:
		if used.has(pd["name"]):
			for k in free.size():
				var e: Array = free[k]
				var taken := false
				for q in teams[1].data["players"]:
					if q["name"] == e[0]:
						taken = true
						break
				if not taken:
					pd["name"] = e[0]
					pd["name_ar"] = e[1]
					free.remove_at(k)
					break
		used[pd["name"]] = true


static func _color_dist(a: Color, b: Color) -> float:
	var dl := absf(a.get_luminance() - b.get_luminance())
	var dc := Vector3(a.r - b.r, a.g - b.g, a.b - b.b).length()
	return dc * 0.7 + dl * 0.6


func choose_kits(home: int, away: int) -> Array:
	var hi := TeamsDB.info(home)
	var ai := TeamsDB.info(away)
	var hk := TeamsDB.parse_kit(hi["home"])
	var ak_home := TeamsDB.parse_kit(ai["home"])
	var ak_away := TeamsDB.parse_kit(ai["away"])
	var d_home := _color_dist(hk["shirt_a"], ak_home["shirt_a"]) + 0.5 * _color_dist(hk["shorts_a"], ak_home["shorts_a"])
	var d_away := _color_dist(hk["shirt_a"], ak_away["shirt_a"]) + 0.5 * _color_dist(hk["shorts_a"], ak_away["shorts_a"])
	var ak := ak_home if d_home > 0.45 or d_home >= d_away else ak_away
	return [hk, ak]


func keeper_kits(kits: Array) -> Array:
	var out: Array = []
	var used: Array = []
	for ti in 2:
		var best := Color.WHITE
		var bs := -INF
		for h in KEEPER_COLORS:
			var c := Color.html(h)
			var s := minf(_color_dist(c, kits[0]["shirt_a"]), _color_dist(c, kits[1]["shirt_a"]))
			for u in used:
				s = minf(s, _color_dist(c, u))
			if s > bs:
				bs = s
				best = c
		used.append(best)
		var dark := best.darkened(0.45)
		var light := best.get_luminance() > 0.55
		out.append({"shirt_a": best, "shirt_b": dark, "sleeve_col": dark, "shorts_a": dark, "shorts_b": best,
			"socks_a": best, "socks_b": dark, "trim_col": dark, "boots_col": Color(0.1, 0.1, 0.1),
			"number_fill": Color(0.08, 0.08, 0.08) if light else Color(0.97, 0.97, 0.97),
			"number_outline": best.lightened(0.5) if not light else dark, "stripes": 0.0, "sock_hoops": 0.0})
	return out


func _empty_stats() -> Dictionary:
	return {"shots": 0, "on_target": 0, "passes": 0, "passes_ok": 0, "fouls": 0, "corners": 0, "offsides": 0,
		"yellow": 0, "red": 0, "saves": 0, "tackles": 0}


func start_match() -> void:
	half = 1
	clock = 0.0
	first_kickoff_team = randi() % 2
	kickoff_team = first_kickoff_team
	_begin_restart({"type": "kickoff", "team": kickoff_team, "pos": Vector3.ZERO})
	match_event.emit("match_start", {})


func _begin_restart(r: Dictionary) -> void:
	restart = r
	set_piece.setup(r)
	_set_phase(Phase.SET_PIECE)
	if human != null:
		human.on_set_piece()
	if r["type"] == "kickoff":
		match_event.emit("kickoff", {"team": r["team"], "half": half})


func _set_phase(p: Phase) -> void:
	phase = p
	phase_time = 0.0
	_fade_sent = false
	phase_changed.emit(p)


# =====================================================================
# main loop
# =====================================================================

func _physics_process(dt: float) -> void:
	phase_time += dt
	if human != null:
		human.update(dt)
	var hp = human.player if human != null else null
	for ti in 2:
		team_ai[ti].update(dt, hp if teams[ti].human else null)
	if phase == Phase.SET_PIECE:
		set_piece.tick(dt)
	for p in players:
		p.physics_tick(dt)
	_separate_players()
	ball.step(dt)
	if ball.held:
		_carry_ball()
	match phase:
		Phase.PLAYING:
			actions.update(dt)
			_check_laws()
			_update_clock(dt)
			_track_possession(dt)
		Phase.SET_PIECE:
			if set_piece.kind != "kickoff":
				_update_clock(dt)
		Phase.STOPPED:
			_update_clock(dt)
			_tick_stopped()
		Phase.GOAL:
			_tick_goal()
		Phase.HALF_TIME:
			_tick_break()
		Phase.FULL_TIME:
			pass
	_prev_ball = ball.position


func _separate_players() -> void:
	var n := players.size()
	for i in n:
		var a: Footballer = players[i]
		for j in range(i + 1, n):
			var b: Footballer = players[j]
			var dx := b.position.x - a.position.x
			var dz := b.position.z - a.position.z
			var d2 := dx * dx + dz * dz
			var min_d := 0.66
			if a.state == Footballer.State.DOWN or b.state == Footballer.State.DOWN:
				min_d = 0.35
			if d2 >= min_d * min_d or d2 < 1e-8:
				continue
			var d := sqrt(d2)
			var push := min_d - d
			var wa := 0.5 + 0.25 * (b.physical - a.physical)
			if a.state == Footballer.State.ACTION and b.state != Footballer.State.ACTION:
				wa *= 0.5
			elif b.state == Footballer.State.ACTION and a.state != Footballer.State.ACTION:
				wa = 1.0 - (1.0 - wa) * 0.5
			wa = clampf(wa, 0.1, 0.9)
			var nx := dx / d
			var nz := dz / d
			a.position.x -= nx * push * wa
			a.position.z -= nz * push * wa
			b.position.x += nx * push * (1.0 - wa)
			b.position.z += nz * push * (1.0 - wa)
	var lx := Pitch.HALF_LENGTH + Pitch.RUNOFF_END - 1.0
	var lz := Pitch.HALF_WIDTH + Pitch.RUNOFF_SIDE - 1.0
	for p in players:
		p.position.x = clampf(p.position.x, -lx, lx)
		p.position.z = clampf(p.position.z, -lz, lz)


func held_ball_point(k: Footballer) -> Vector3:
	var over_head: bool = k.act_kind in ["hold", "throw_in"] or (phase == Phase.SET_PIECE and set_piece.kind == "throw_in" and k == set_piece.taker)
	var hands := k.position + k.forward() * (0.05 if over_head else 0.32) + Vector3.UP * (2.02 if over_head else 1.05)
	if k.state == Footballer.State.ACTION and k.act_clip != null and k.act_clip.has_contact() and not k.act_contact_done and k.act_speed > 0.0:
		var u := clampf(k.act_time / maxf(k.act_clip.contact_time, 0.01), 0.0, 1.0)
		var cw := k.contact_world()
		cw.y = maxf(cw.y, Ball.RADIUS)
		return hands.lerp(cw, u * u)
	return hands


func _carry_ball() -> void:
	var k = ball.owner_player
	if k == null or not is_instance_valid(k):
		ball.held = false
		return
	if k.keeper and phase == Phase.PLAYING:
		# he may not carry the ball in his hands out of his penalty area
		var side: int = -teams[k.team].attack_dir
		var gx := Pitch.HALF_LENGTH * side
		var depth: float = (k.position.x - gx) * -side
		var lim_d := Pitch.PENALTY_AREA_DEPTH - 0.45
		var lim_z := Pitch.PENALTY_AREA_HALF_WIDTH - 0.45
		if depth > lim_d:
			k.position.x = gx - side * lim_d
			if k.vel.x * -side > 0.0:
				k.vel.x = 0.0
		if absf(k.position.z) > lim_z:
			k.position.z = signf(k.position.z) * lim_z
			if k.vel.z * signf(k.position.z) > 0.0:
				k.vel.z = 0.0
	ball.position = held_ball_point(k)
	ball.vel = k.vel
	ball.spin = Vector3.ZERO


## predicted ball positions every PATH_DT seconds from now. The flight is
## deterministic until somebody plays the ball (which clears the cache), so a
## path stays valid while the ball flies: each tick only drops the samples that
## are behind it, checking that the ball really is where the path said.
func ball_path(duration: float) -> PackedVector3Array:
	var now := ball.sim_time
	if _path_key >= 0.0:
		var k := int(round((now - _path_key) / PATH_DT))
		if k >= 0 and k < _path.size() - 1 and _path[k].distance_squared_to(ball.position) < 1e-6:
			if k > 0:
				_path = _path.slice(k)
				_path_len -= float(k) * PATH_DT
			_path_key = now
		else:
			_path_key = -1.0
	if _path_key < 0.0 or _path_len < duration - 1e-4:
		_path_len = maxf(duration, PATH_MIN)
		_path = ball.predict(_path_len, PATH_DT)
		_path_key = now
	# callers look at (at least 1.6 s of) the time they asked for, no further
	var n := int(ceil(maxf(duration, 1.6) / PATH_DT - 1e-4)) + 1
	return _path if n >= _path.size() else _path.slice(0, n)


# =====================================================================
# queries used by the AI
# =====================================================================

func set_piece_active() -> bool:
	return phase != Phase.PLAYING


func set_piece_steer(p: Footballer) -> void:
	set_piece.steer(p)


func loose_ball_team() -> int:
	var a: float = team_ai[0].first_time
	var b: float = team_ai[1].first_time
	if a == INF and b == INF:
		return -1
	return 0 if a <= b else 1


func is_offside_position(q: Footballer, team: Team) -> bool:
	var dir := float(team.attack_dir)
	var qx := q.position.x * dir
	if qx <= 0.0:
		return false
	if qx <= ball.position.x * dir:
		return false
	var line := team.offside_line_x() * dir
	return qx > line + 0.15


func try_tackle(p: Footballer, slide: bool) -> bool:
	return actions.tackle(p, slide)


func perform_shot(p: Footballer, target: Vector3, power: float, finesse := false) -> bool:
	return actions.shoot(p, target, power, finesse)


func perform_pass(p: Footballer, receiver, target: Vector3, kind: String, power: float) -> bool:
	return actions.pass_ball(p, receiver, target, kind, power)


func controlled_player():
	return human.player if human != null else null


## the intended receiver of the last pass while the ball is travelling to him
func pass_receiver(team_idx: int):
	if _pass_pending.is_empty() or int(_pass_pending.get("team", -1)) != team_idx:
		return null
	if ball.sim_time - float(_pass_pending.get("time", 0.0)) > 3.5:
		return null
	var r = _pass_pending.get("receiver")
	return r if r != null and is_instance_valid(r) and not r.sent_off else null


func game_seconds() -> float:
	return (half - 1) * HALF_SECONDS + clock


func clock_text() -> String:
	var s := int(game_seconds())
	return "%02d:%02d" % [s / 60, s % 60]


func game_minute() -> String:
	var base := (half - 1) * 45
	var mins := int(clock / 60.0) + 1
	if mins > 45:
		return "%d+%d'" % [base + 45, mins - 45]
	return "%d'" % (base + mins)


# =====================================================================
# notifications from actions
# =====================================================================

func on_dribble_touch(p: Footballer) -> void:
	match_event.emit("touch", {"player": p})


func on_kick_started(p: Footballer, kind: String, receiver, target: Vector3) -> void:
	match_event.emit("kick_start", {"player": p, "kind": kind, "receiver": receiver, "target": target})


func on_claim(p: Footballer, prev) -> void:
	_path_key = -1.0
	if phase != Phase.PLAYING:
		return
	if offside_snapshot.has(p) and offside_team == p.team:
		_offside(p)
		return
	offside_snapshot.clear()
	if not _pass_pending.is_empty():
		if int(_pass_pending["team"]) == p.team:
			stats[p.team]["passes_ok"] += 1
			team_ai[p.team].on_pass_received(p, _pass_pending.get("passer"))
		_pass_pending = {}
	match_event.emit("claim", {"player": p, "prev": prev})
	if human != null:
		human.on_claim(p)


func on_ball_touched(p: Footballer, deliberate: bool, kind: String) -> void:
	_path_key = -1.0
	if phase != Phase.PLAYING:
		return
	if offside_snapshot.has(p) and offside_team == p.team:
		_offside(p)
		return
	if deliberate and p.team != offside_team:
		offside_snapshot.clear()
	if deliberate:
		_pass_pending = {}
	last_play = {"player": p, "team": p.team, "kind": kind, "time": ball.sim_time}
	match_event.emit(kind, {"player": p})


func on_ball_played(p: Footballer, kind: String, receiver, target: Vector3) -> void:
	var from_restart := phase == Phase.SET_PIECE
	var restart_kind := set_piece.kind
	if phase != Phase.PLAYING and not from_restart:
		return
	# a team-mate playing the ball on first time completes the previous pass
	if not _pass_pending.is_empty() and int(_pass_pending["team"]) == p.team and _pass_pending.get("passer") != p:
		stats[p.team]["passes_ok"] += 1
		team_ai[p.team].on_pass_received(p, _pass_pending.get("passer"))
		_pass_pending = {}
	if not from_restart and offside_snapshot.has(p) and offside_team == p.team:
		_offside(p)
		return
	if from_restart:
		_set_phase(Phase.PLAYING)
		match_event.emit("restart", {"kind": restart_kind})
	# offside is judged at the moment a team-mate plays the ball
	offside_snapshot.clear()
	offside_team = p.team
	if not (from_restart and restart_kind in ["throw_in", "corner", "goal_kick"]):
		var t: Team = teams[p.team]
		for q in t.players:
			if q != p and is_offside_position(q, t):
				offside_snapshot[q] = true
	# a header only counts as a pass when it was meant for a team-mate
	if kind in ["pass", "through", "lob", "lob_low", "through_lob", "through_lob_low", "cross", "throw_in", "throw", "punt"] or (kind == "header" and receiver != null):
		stats[p.team]["passes"] += 1
		_pass_pending = {"team": p.team, "receiver": receiver, "time": ball.sim_time, "passer": p}
	else:
		_pass_pending = {}
	if kind in ["shot", "header_shot"]:
		stats[p.team]["shots"] += 1
		if _on_target(p.team):
			stats[p.team]["on_target"] += 1
	if kind == "corner":
		pass
	last_play = {"player": p, "team": p.team, "kind": kind, "receiver": receiver, "target": target, "time": ball.sim_time}
	match_event.emit("kick", {"player": p, "kind": kind, "receiver": receiver, "speed": ball.vel.length(), "target": target})
	if human != null:
		human.on_ball_played(p, kind, receiver)
	if from_restart and restart_kind == "penalty":
		var dfd: Team = teams[p.team].opponent
		keeper_ai.penalty_kicked(dfd.keeper(), dfd)


func _on_target(team_idx: int) -> bool:
	var t: Team = teams[team_idx]
	var gx := t.opp_goal_x()
	var side := signf(gx)
	var path := ball.predict(3.0, 0.02)
	for pt in path:
		if (pt.x - gx) * side >= 0.0:
			return absf(pt.z) < Pitch.GOAL_HALF_WIDTH and pt.y < Pitch.GOAL_HEIGHT
	return false


func on_foul(offender: Footballer, victim: Footballer, severity: float) -> void:
	if phase != Phase.PLAYING:
		return
	var off_team: Team = teams[offender.team]
	var def_side := -off_team.attack_dir
	var pos := victim.position
	var penalty := Pitch.in_penalty_area(pos, def_side, 0.0)
	var card := ""
	if _is_dogso(offender, victim) and severity > 0.3:
		card = "red" if not penalty else "yellow"
	elif severity > 0.55 and randf() < severity * 0.75:
		card = "yellow"
	if severity > 0.92 and randf() < 0.25:
		card = "red"
	stats[offender.team]["fouls"] += 1
	match_event.emit("foul", {"offender": offender, "victim": victim, "penalty": penalty})
	var spot := Pitch.penalty_spot(def_side) if penalty else Pitch.clamp_to_pitch(pos, -0.5)
	_stop("penalty" if penalty else "free_kick", victim.team, spot, {"card": card, "offender": offender, "victim": victim})


func _is_dogso(offender: Footballer, victim: Footballer) -> bool:
	var vt: Team = teams[victim.team]
	var goal := vt.opp_goal()
	var d := Vector2(victim.position.x - goal.x, victim.position.z - goal.z).length()
	if d > 30.0:
		return false
	var vd := absf(goal.x - victim.position.x)
	for q in vt.opponent.players:
		if q == offender or q.keeper:
			continue
		if absf(goal.x - q.position.x) < vd and absf(q.position.z - victim.position.z) < 12.0:
			return false
	return true


func _offside(p: Footballer) -> void:
	stats[p.team]["offsides"] += 1
	var pos := Pitch.clamp_to_pitch(p.position, -0.5)
	_stop("free_kick", 1 - p.team, pos, {"indirect": true, "reason": "offside", "offender": p})
	match_event.emit("offside", {"player": p})


# =====================================================================
# laws: goals, out of play
# =====================================================================

func _check_laws() -> void:
	var b := ball.position
	var p0 := _prev_ball
	var lim_x := Pitch.HALF_LENGTH + Ball.RADIUS
	var lim_z := Pitch.HALF_WIDTH + Ball.RADIUS
	if absf(b.x) > lim_x and absf(p0.x) <= lim_x:
		var side := int(signf(b.x))
		var u := (lim_x - absf(p0.x)) / maxf(absf(b.x) - absf(p0.x), 1e-5)
		var cross := p0.lerp(b, clampf(u, 0.0, 1.0))
		if absf(cross.z) < Pitch.GOAL_HALF_WIDTH - 0.02 and cross.y < Pitch.GOAL_HEIGHT - 0.02:
			_goal(side)
		else:
			_ball_out_goal_line(side, cross)
		return
	if absf(b.z) > lim_z and absf(p0.z) <= lim_z:
		_ball_out_touchline(b)


func _team_attacking(side: int) -> Team:
	return teams[0] if teams[0].attack_dir == side else teams[1]


func _goal(side: int) -> void:
	var st: Team = _team_attacking(side)
	var scorer = ball.last_touch
	var own_goal: bool = scorer != null and scorer.team != st.index
	st.score += 1
	var minute := game_minute()
	var name: String = scorer.display_name if scorer != null else "?"
	scorers.append({"team": st.index, "name": name, "minute": minute, "own_goal": own_goal})
	if ball.owner_player != null:
		ball.owner_player.release_ball()
	var run_to := Vector3.ZERO
	if scorer != null:
		run_to = Vector3(signf(scorer.position.x + 0.01) * (Pitch.HALF_LENGTH - 4.0), 0.0, signf(scorer.position.z + 0.01) * (Pitch.HALF_WIDTH - 3.0))
	goal_info = {"team": st.index, "scorer": scorer, "own_goal": own_goal, "run_to": run_to, "celebrated": false, "sad": {}}
	kickoff_team = st.opponent.index
	offside_snapshot.clear()
	_pass_pending = {}
	_set_phase(Phase.GOAL)
	match_event.emit("goal", {"team": st.index, "scorer": scorer, "name": name, "minute": minute, "own_goal": own_goal,
		"score": [teams[0].score, teams[1].score]})


func _ball_out_touchline(b: Vector3) -> void:
	var lt := ball.last_touch_team
	var team_idx := 1 - lt if lt >= 0 else 0
	var pos := Vector3(clampf(b.x, -Pitch.HALF_LENGTH + 1.0, Pitch.HALF_LENGTH - 1.0), 0.0, signf(b.z) * Pitch.HALF_WIDTH)
	_stop("throw_in", team_idx, pos)


func _ball_out_goal_line(side: int, cross: Vector3) -> void:
	var defending: Team = _team_attacking(-side)
	if ball.last_touch_team == defending.index:
		var att: Team = defending.opponent
		stats[att.index]["corners"] += 1
		var sz := signf(cross.z) if absf(cross.z) > 0.01 else 1.0
		_stop("corner", att.index, Vector3(side * Pitch.HALF_LENGTH, 0.0, sz * Pitch.HALF_WIDTH))
	else:
		_stop("goal_kick", defending.index, Vector3(side * Pitch.HALF_LENGTH, 0.0, cross.z))


func _stop(kind: String, team_idx: int, pos: Vector3, extra := {}) -> void:
	restart = {"type": kind, "team": team_idx, "pos": pos}
	restart.merge(extra, true)
	_card_shown = false
	offside_snapshot.clear()
	_pass_pending = {}
	if ball.owner_player != null and not ball.held:
		ball.owner_player.release_ball()
	_set_phase(Phase.STOPPED)
	match_event.emit("whistle", {"kind": kind, "team": team_idx, "pos": pos})
	match_event.emit(kind, {"team": team_idx, "pos": pos, "data": restart})


func _tick_stopped() -> void:
	if not _card_shown and phase_time > 0.8:
		_card_shown = true
		var card: String = restart.get("card", "")
		if card != "":
			_book(restart["offender"], card)
	if phase_time > STOP_DELAY and not _fade_sent:
		_fade_sent = true
		fade_requested.emit(FADE)
	if phase_time > STOP_DELAY + FADE:
		if _time_up() and restart.get("type", "") != "penalty":
			_end_half()
			return
		_apply_send_offs()
		_begin_restart(restart)


func _book(p: Footballer, card: String) -> void:
	if p == null or not is_instance_valid(p):
		return
	var final_card := card
	if card == "yellow":
		p.yellow_cards += 1
		stats[p.team]["yellow"] += 1
		if p.yellow_cards >= 2:
			final_card = "second_yellow"
	if final_card != "yellow":
		stats[p.team]["red"] += 1
		p.sent_off = true
	bookings.append({"team": p.team, "name": p.display_name, "minute": game_minute(), "card": final_card})
	match_event.emit("card", {"player": p, "card": final_card})


func _apply_send_offs() -> void:
	for p in players.duplicate():
		if p.sent_off:
			_remove_player(p)


func _remove_player(p: Footballer) -> void:
	var t: Team = teams[p.team]
	t.players.erase(p)
	players.erase(p)
	sent_off_players.append(p)
	if ball.owner_player == p:
		ball.owner_player = null
		ball.held = false
	p.visible = false
	p.process_mode = Node.PROCESS_MODE_DISABLED
	p.position = Vector3(0.0, -100.0, 0.0)
	if p.keeper:
		# an outfield player goes in goal
		var best: Footballer = null
		for q in t.players:
			if q.role == "CB" or best == null:
				best = q
		if best != null:
			best.keeper = true
			best.keeping = 0.35
	if human != null and human.player == p:
		human.player = null


func _tick_goal() -> void:
	if phase_time > 5.0 and not _fade_sent:
		_fade_sent = true
		fade_requested.emit(FADE)
	if phase_time > 5.0 + FADE:
		if _time_up():
			_end_half()
			return
		_begin_restart({"type": "kickoff", "team": kickoff_team, "pos": Vector3.ZERO})


func goal_steer(p: Footballer) -> void:
	var scorer = goal_info.get("scorer")
	var tidx: int = goal_info.get("team", 0)
	var own: bool = goal_info.get("own_goal", false)
	if p == scorer and not own:
		if phase_time < 2.4 and not goal_info.get("celebrated", false):
			var to: Vector3 = goal_info["run_to"] - p.position
			to.y = 0.0
			if to.length() > 2.0:
				p.set_move(to, p.top_speed(true) * 0.85, true)
				return
		if not goal_info.get("celebrated", false) and p.state == Footballer.State.MOVE:
			goal_info["celebrated"] = true
			var c := AnimLib.clip(&"gf_celebration_happy_extreme_000_decel_decel" if randf() < 0.6 else &"gf_celebration_happy_normal_000")
			if c != null:
				p.play_action(c, {"kind": "celebrate", "blend": 0.2})
				return
		p.stop_move()
		return
	if p.team == tidx:
		if scorer != null and is_instance_valid(scorer) and not p.keeper and phase_time > 0.6:
			var d: Vector3 = scorer.position - p.position
			d.y = 0.0
			if d.length() > 2.5:
				p.set_move(d, p.top_speed(false) * 0.9, false)
				return
		p.stop_move()
		if scorer != null and is_instance_valid(scorer):
			p.face_towards(scorer.position)
		return
	p.stop_move()
	var sad: Dictionary = goal_info["sad"]
	if not sad.has(p) and phase_time > 1.0 and p.state == Footballer.State.MOVE:
		sad[p] = true
		if randf() < 0.45:
			var c2 := AnimLib.clip(&"gf_celebration_sad_normal_000" if randf() < 0.5 else &"gf_celebration_sad_normal_000_M")
			if c2 != null:
				p.play_action(c2, {"kind": "sad", "blend": 0.3})


# =====================================================================
# clock and halves
# =====================================================================

func _update_clock(dt: float) -> void:
	clock += dt * clock_scale
	if clock >= HALF_SECONDS and not added_announced:
		added_announced = true
		var mins := 1 + randi() % 3
		if half == 2:
			mins += 1
		added_time = mins * 60.0
		match_event.emit("added_time", {"minutes": mins})
	if phase == Phase.PLAYING and _time_up():
		var danger := absf(ball.position.x) > Pitch.HALF_LENGTH - 24.0 and (ball.owner_player != null or ball.ground_speed() > 3.0)
		if not danger or clock >= HALF_SECONDS + added_time + 25.0:
			_end_half()


func _time_up() -> bool:
	return added_announced and clock >= HALF_SECONDS + added_time


func _end_half() -> void:
	match_event.emit("whistle_end", {"half": half})
	if ball.owner_player != null and not ball.held:
		ball.owner_player.release_ball()
	if half == 1:
		_set_phase(Phase.HALF_TIME)
		_break_time = 0.0
		match_event.emit("half_time", {"score": [teams[0].score, teams[1].score]})
	else:
		_set_phase(Phase.FULL_TIME)
		match_event.emit("full_time", result())


func _tick_break() -> void:
	if auto_continue and phase_time > 6.0:
		continue_after_break()


## second half (called by the HUD's continue button or automatically)
func continue_after_break() -> void:
	if phase != Phase.HALF_TIME:
		return
	half = 2
	clock = 0.0
	added_time = 0.0
	added_announced = false
	for t in teams:
		t.attack_dir = -t.attack_dir
	kickoff_team = 1 - first_kickoff_team
	_begin_restart({"type": "kickoff", "team": kickoff_team, "pos": Vector3.ZERO})


func result() -> Dictionary:
	var tot := maxf(possession[0] + possession[1], 0.001)
	return {"score": [teams[0].score, teams[1].score], "names": [teams[0].name, teams[1].name],
		"short": [teams[0].short_name, teams[1].short_name], "stats": stats,
		"possession": [possession[0] / tot, possession[1] / tot], "scorers": scorers, "bookings": bookings}


func _track_possession(dt: float) -> void:
	var o = ball.owner_player
	var t := -1
	if o != null:
		t = o.team
	elif ball.last_touch_team >= 0:
		t = ball.last_touch_team
	if t >= 0:
		possession[t] += dt


# =====================================================================
# ball events
# =====================================================================

func _on_hit_net(strength: float) -> void:
	var side := int(signf(ball.position.x))
	stadium.net_impact(side, ball.position, strength)
	match_event.emit("net", {"strength": strength})


func _on_woodwork(point: Vector3, strength: float) -> void:
	match_event.emit("woodwork", {"point": point, "strength": strength})
