extends SceneTree
## Headless AI vs AI match: runs the simulation as fast as possible and reports
## events, stats and sanity checks (stuck phases, players outside the arena, NaNs,
## ball possession stalls).
## usage: godot --headless --path . -s res://tests/sim_test.gd -- [half_minutes] [home] [away] [seed]

var m: Match
var ticks := 0
var counts := {}
var log_lines: Array = []
var problems: Array = []
var last_phase := -1
var phase_ticks := 0
var max_phase_ticks := {}
var owner_ticks := 0
var last_owner = null
var t0 := 0
var stall_ticks := 0
var args: PackedStringArray
var verbose := false
var dump_path := ""
var frames: Array = []
var pending_pass: Dictionary = {}
var tick_us: PackedInt32Array = PackedInt32Array()
var tick_events: Array = []
var pass_stats := {}   # key -> [n, ok, sum_pred, n_pred]
var kick_starts := {}  # player -> [time, {player: pos}]
var gains := {}        # "team kind" -> [count, sum_gain, n_fwd(>5m), n_back(<-5m)]


func _v(v: Vector3) -> String:
	return "(%.1f,%.1f)" % [v.x, v.z]


func _initialize() -> void:
	args = OS.get_cmdline_user_args()
	var half_min := float(args[0]) if args.size() > 0 else 2.0
	var home := int(args[1]) if args.size() > 1 else 0
	var away := int(args[2]) if args.size() > 2 else 1
	if args.size() > 3:
		seed(int(args[3]))
	verbose = args.size() > 4 and args[4] == "v"
	if args.size() > 5:
		dump_path = args[5]
	m = Match.new()
	m.name = "Match"
	root.add_child(m)
	m.setup({"home": home, "away": away, "difficulty": 2, "half_minutes": half_min, "human_team": -1, "quality": 0})
	m.set_physics_process(false)
	if verbose:
		m.set_meta("ai_debug", true)
	m.match_event.connect(_on_event)
	m.start_match()
	t0 = Time.get_ticks_msec()


func _pass_done(success: bool, how: String) -> void:
	if pending_pass.is_empty():
		return
	var keys: Array = [pending_pass["kind"], "%s %s" % [pending_pass["kind"], pending_pass["bucket"]], "fail:" + how if not success else "ok"]
	for k in keys:
		var st: Array = pass_stats.get(k, [0, 0, 0.0, 0])
		st[0] += 1
		if success:
			st[1] += 1
		if float(pending_pass["pred"]) >= 0.0:
			st[2] += float(pending_pass["pred"])
			st[3] += 1
		pass_stats[k] = st
	pending_pass = {}


func _track_pass(kind: String, data: Dictionary) -> void:
	var pl = data.get("player")
	match kind:
		"kick_start":
			var snap := {}
			for q in m.players:
				snap[q] = q.position
			kick_starts[pl] = [m.ball.sim_time, snap]
		"kick":
			if not pending_pass.is_empty():
				_pass_done(pl.team == int(pending_pass["team"]), "kicked_by_opp")
			var k: String = data.get("kind", "")
			if k in ["pass", "through", "lob", "cross"]:
				var tgt: Vector3 = data.get("target", pl.position)
				var d: float = Vector2(tgt.x - pl.position.x, tgt.z - pl.position.z).length()
				var bucket := "0-10" if d < 10.0 else ("10-20" if d < 20.0 else ("20-30" if d < 30.0 else "30+"))
				var opp_pos := {}
				for q in m.players:
					opp_pos[q] = q.position
				var r = data.get("receiver")
				var gk := "%d %s" % [pl.team, k]
				var g: Array = gains.get(gk, [0, 0.0, 0, 0])
				var gain: float = (tgt.x - pl.position.x) * m.teams[pl.team].attack_dir
				g[0] += 1
				g[1] += gain
				if gain > 5.0:
					g[2] += 1
				elif gain < -5.0:
					g[3] += 1
				gains[gk] = g
				pending_pass = {"kind": k, "team": pl.team, "bucket": bucket, "pred": m.get_meta("ai_pass_ok", -1.0),
					"from": pl.position, "target": tgt, "recv_pos": r.position if r != null else Vector3.INF, "pos": opp_pos, "t": m.ball.sim_time,
					"speed": float(data.get("speed", 0.0)), "passer": pl.display_name, "ks": kick_starts.get(pl, [m.ball.sim_time, opp_pos])}
				m.set_meta("ai_pass_ok", -1.0)
		"claim", "keeper_catch":
			if not pending_pass.is_empty():
				if verbose and pl.team != int(pending_pass["team"]) and pending_pass["kind"] == "pass":
					var a: Vector3 = pending_pass["from"]
					var tg: Vector3 = pending_pass["target"]
					var p0: Vector3 = pending_pass["pos"][pl]
					var ab := Vector3(tg.x - a.x, 0, tg.z - a.z)
					var ap := Vector3(p0.x - a.x, 0, p0.z - a.z)
					var u := clampf(ap.dot(ab) / maxf(ab.length_squared(), 0.01), 0.0, 1.0)
					var lane := (ap - ab * u).length()
					var ks: Array = pending_pass["ks"]
					log_lines.append("[%s] PASSFAIL %s d=%.1f spd=%.1f pred=%.2f from %s tgt %s recv@%s | %s was at %s (at kick start %.2fs before: %s) lane=%.1f u=%.2f claimed at %s after %.2fs" % [
						m.clock_text(), pending_pass["passer"], ab.length(), pending_pass["speed"], float(pending_pass["pred"]), _v(a), _v(tg), _v(pending_pass["recv_pos"]),
						pl.display_name, _v(p0), float(pending_pass["t"]) - float(ks[0]), _v(ks[1].get(pl, Vector3.ZERO)), lane, u, _v(m.ball.position), m.ball.sim_time - float(pending_pass["t"])])
				_pass_done(pl.team == int(pending_pass["team"]), "claimed_by_opp")
		"throw_in", "corner", "goal_kick":
			if not pending_pass.is_empty():
				_pass_done(false, "out")
		"offside":
			if not pending_pass.is_empty():
				_pass_done(false, "offside")
		"free_kick", "penalty", "goal":
			pending_pass = {}


func _on_event(kind: String, data: Dictionary) -> void:
	counts[kind] = int(counts.get(kind, 0)) + 1
	tick_events.append(kind)
	_track_pass(kind, data)
	if verbose and kind in ["kick", "claim", "block", "tackle_won", "interception", "heavy_touch", "miskick", "keeper_catch", "save", "restart"]:
		var pl = data.get("player")
		var desc := ""
		if pl != null:
			desc = "%s(%d %s) at %s" % [pl.display_name, pl.team, pl.role, _v(pl.position)]
		if kind == "kick":
			var r = data.get("receiver")
			desc += " %s spd=%.1f -> %s" % [data.get("kind", ""), float(data.get("speed", 0.0)), r.display_name + "(" + r.role + ")" if r != null else "space"]
		log_lines.append("[%s] %s %s" % [m.clock_text(), kind, desc])
	if kind in ["goal", "offside", "foul", "card", "corner", "goal_kick", "throw_in", "free_kick", "penalty", "half_time", "full_time", "save", "woodwork", "added_time"]:
		var extra := ""
		match kind:
			"goal":
				extra = "%s %s (%s) %s" % [data.get("name", ""), data.get("minute", ""), "OG" if data.get("own_goal", false) else "", str(data.get("score"))]
			"card":
				extra = "%s %s" % [data["player"].display_name, data["card"]]
			"foul":
				extra = "%s on %s pen=%s" % [data["offender"].display_name, data["victim"].display_name, data["penalty"]]
			"offside":
				extra = data["player"].display_name
			"save":
				extra = "%s catch=%s" % [data["player"].display_name, data.get("catch", false)]
			_:
				extra = str(data.get("team", ""))
		log_lines.append("[%s] %s %s" % [m.clock_text(), kind, extra])


func _process(_delta: float) -> bool:
	for i in 60:
		var t_a := Time.get_ticks_usec()
		tick_events.clear()
		m._physics_process(1.0 / 60.0)
		var dus := Time.get_ticks_usec() - t_a
		tick_us.append(dus)
		if dus > 12000 and OS.get_cmdline_user_args().has("spikes"):
			print("SPIKE %.1f ms tick %d phase %d events %s" % [dus / 1000.0, ticks, m.phase, str(tick_events)])
		ticks += 1
		_checks()
		if m.phase == Match.Phase.FULL_TIME:
			_report()
			return true
		if ticks > 60 * 60 * 40:
			problems.append("match did not finish")
			_report()
			return true
	return false


func _dump_frame() -> void:
	var ps: Array = []
	for p in m.players:
		var role := ""
		var ai = m.team_ai[p.team]
		var br = ai.brains[p.slot]
		role = ["SHAPE", "CHASE", "PRESS", "COVER", "MARK", "SUPPORT", "RUN", "CARRIER", "KEEPER", "SETPIECE"][br.role]
		ps.append([p.team, p.slot, snappedf(p.position.x, 0.01), snappedf(p.position.z, 0.01), snappedf(p.vel.x, 0.01), snappedf(p.vel.z, 0.01), p.role, role, p.state])
	var o = m.ball.owner_player
	frames.append({"t": m.clock_text(), "ph": m.phase, "b": [snappedf(m.ball.position.x, 0.01), snappedf(m.ball.position.z, 0.01), snappedf(m.ball.position.y, 0.01)],
		"o": [o.team, o.slot] if o != null else null, "p": ps, "s": [m.teams[0].score, m.teams[1].score], "dir": [m.teams[0].attack_dir, m.teams[1].attack_dir]})


func _checks() -> void:
	if dump_path != "" and ticks % 15 == 0:
		_dump_frame()
	if m.phase != last_phase:
		last_phase = m.phase
		phase_ticks = 0
	phase_ticks += 1
	var key := str(m.phase)
	max_phase_ticks[key] = maxi(int(max_phase_ticks.get(key, 0)), phase_ticks)
	if m.phase == Match.Phase.SET_PIECE and phase_ticks == 60 * 12:
		problems.append("set piece %s stuck at %s (taker=%s state=%d)" % [m.set_piece.kind, m.clock_text(), m.set_piece.taker.display_name if m.set_piece.taker else "-", m.set_piece.taker.state if m.set_piece.taker else -1])
	var b := m.ball.position
	if is_nan(b.x) or is_nan(b.y) or is_nan(b.z):
		problems.append("ball NaN at %s" % m.clock_text())
	for p in m.players:
		var q: Vector3 = p.position
		if is_nan(q.x) or absf(q.x) > 70.0 or absf(q.z) > 50.0:
			problems.append("player %s out of arena %s" % [p.display_name, str(q)])
	# ball stalled in play (nobody gets to a free ball)
	if m.phase == Match.Phase.PLAYING and m.ball.owner_player == null and m.ball.vel.length() < 0.05:
		stall_ticks += 1
		if stall_ticks == 60 * 6:
			problems.append("free ball stalled at %s pos=%s" % [m.clock_text(), str(b)])
	else:
		stall_ticks = 0
	# Law 12: the ball in a keeper's hands only inside his own penalty area
	var ho = m.ball.owner_player
	if m.phase == Match.Phase.PLAYING and m.ball.held and ho != null and ho.keeper:
		var side: int = -m.teams[ho.team].attack_dir
		if not Pitch.in_penalty_area(ho.position, side, 0.5) or not Pitch.in_penalty_area(Vector3(b.x, 0.0, b.z), side, 0.6):
			problems.append("keeper %s holds the ball outside his area at %s (%s)" % [ho.display_name, m.clock_text(), str(ho.position)])
	if m.ball.owner_player != last_owner:
		last_owner = m.ball.owner_player
		owner_ticks = 0
	owner_ticks += 1
	if m.phase == Match.Phase.PLAYING and last_owner != null and owner_ticks == 60 * 25:
		problems.append("%s kept the ball 25 s at %s" % [last_owner.display_name, m.clock_text()])


func _report() -> void:
	if dump_path != "":
		var f := FileAccess.open(dump_path, FileAccess.WRITE)
		f.store_string(JSON.stringify(frames))
		f.close()
	var el := (Time.get_ticks_msec() - t0) / 1000.0
	var r := m.result()
	print("==== RESULT %s %d - %d %s   (sim %.0f s in %.1f s real, %.1fx)" % [r["short"][0], r["score"][0], r["score"][1], r["short"][1], ticks / 60.0, el, ticks / 60.0 / maxf(el, 0.01)])
	for ti in 2:
		var s: Dictionary = r["stats"][ti]
		print("  %s poss %.0f%% shots %d (%d on) passes %d/%d fouls %d corners %d offsides %d saves %d tackles %d Y%d R%d" % [r["short"][ti], r["possession"][ti] * 100.0, s["shots"], s["on_target"], s["passes_ok"], s["passes"], s["fouls"], s["corners"], s["offsides"], s["saves"], s["tackles"], s["yellow"], s["red"]])
	var sorted_us := tick_us.duplicate()
	sorted_us.sort()
	if sorted_us.size() > 0:
		var avg := 0.0
		for v in sorted_us:
			avg += v
		avg /= sorted_us.size()
		print("tick cost: avg %.2f ms  p99 %.2f ms  max %.2f ms" % [avg / 1000.0, sorted_us[int(sorted_us.size() * 0.99)] / 1000.0, sorted_us[sorted_us.size() - 1] / 1000.0])
	print("events: ", counts)
	print("max ticks per phase: ", max_phase_ticks)
	for gk in gains:
		var g: Array = gains[gk]
		print("  gain %-10s n=%3d mean %.1f m  fwd>5m %d  back<-5m %d" % [gk, g[0], g[1] / maxf(1.0, g[0]), g[2], g[3]])
	var pk := pass_stats.keys()
	pk.sort()
	for k in pk:
		var st: Array = pass_stats[k]
		print("  pass %-14s n=%3d ok=%3d (%.0f%%) predicted %.0f%%" % [k, st[0], st[1], 100.0 * st[1] / maxf(1.0, st[0]), 100.0 * st[2] / maxf(1.0, st[3])])
	for l in log_lines:
		print("  ", l)
	if problems.is_empty():
		print("SANITY OK")
	else:
		print("PROBLEMS (%d):" % problems.size())
		for p in problems.slice(0, 30):
			print("  ! ", p)
