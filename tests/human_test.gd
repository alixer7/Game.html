extends SceneTree
## End-to-end test of the real match screen (camera, HUD, indicators, touch
## controls, audio) with a scripted "thumb" playing for the human team: it moves
## with the analog stick, passes, shoots, tackles, switches and takes set pieces
## through the same input interface the touch controls provide.
## usage: godot --headless --fixed-fps 60 --path . -s res://tests/human_test.gd -- [half_minutes] [seed] [frames_out_dir]

class Thumb:
	var m: Match
	var h: HumanController
	var cam: Camera3D
	var t := 0.0
	var stick := Vector2.ZERO
	var events: Array = []
	var held := {}
	var hold_btn := ""
	var hold_until := 0.0
	var next_action := 0.0
	var log: Dictionary = {}
	var last_release := -1.0

	func get_stick() -> Vector2:
		return stick

	func consume_events() -> Array:
		var e := events
		events = []
		return e

	func is_held(b: String) -> bool:
		return bool(held.get(b, false))

	func _press(b: String, dur: float) -> void:
		held[b] = true
		events.append([b, true])
		hold_btn = b
		hold_until = t + dur
		log[b] = int(log.get(b, 0)) + 1

	func _stick_towards(world_dir: Vector3) -> Vector2:
		var right := Vector3(cam.global_transform.basis.x.x, 0, cam.global_transform.basis.x.z).normalized()
		var fwd := Vector3(-cam.global_transform.basis.z.x, 0, -cam.global_transform.basis.z.z).normalized()
		var d := Vector3(world_dir.x, 0, world_dir.z).normalized()
		return Vector2(d.dot(right), -d.dot(fwd))

	func tick(dt: float) -> void:
		t += dt
		var p: Footballer = h.player
		if p == null:
			return
		if hold_btn != "" and t >= hold_until:
			held[hold_btn] = false
			events.append([hold_btn, false])
			if hold_btn in ["A", "B", "X", "Y"] and h.attack_mode:
				last_release = t
			hold_btn = ""
		var ball: Ball = m.ball
		var goal := h.team.opp_goal()
		var to_goal := goal - p.position
		if hold_btn != "":
			return  # keep aiming where we aimed while the button is held
		var mag := 1.0
		var target_dir: Vector3
		if p.has_ball():
			# dribble towards goal, drifting away from the nearest opponent
			target_dir = to_goal.normalized()
		else:
			target_dir = (ball.position - p.position)
			mag = clampf(target_dir.length() / 6.0, 0.3, 1.0)
		stick = _stick_towards(target_dir) * mag if target_dir.length() > 0.01 else Vector2.ZERO
		held["R"] = p.has_ball() and to_goal.length() > 30.0 and randf() < 0.5 or (not h.attack_mode and (ball.position - p.position).length() > 10.0)
		if t < next_action:
			return
		next_action = t + randf_range(0.35, 0.8)
		if m.phase == Match.Phase.SET_PIECE:
			if p == m.set_piece.taker:
				_press("A" if randf() < 0.7 else "X", randf_range(0.1, 0.5))
			return
		if m.phase != Match.Phase.PLAYING:
			return
		if p.has_ball():
			# play like a sensible human: the AI's best option, executed with the stick and buttons
			var ai = m.team_ai[h.team.index]
			var opts: Array = ai.evaluate_options(p, ai._pressure(p))
			if opts.is_empty():
				return
			var best: Dictionary = opts[0]
			match best["kind"]:
				"shot":
					stick = _stick_towards(Vector3(goal.x, 0, randf_range(-2.5, 2.5)) - p.position)
					_press("B", randf_range(0.3, 0.55))
				"pass", "through", "lob", "cross":
					var tgt: Vector3 = best["target"]
					stick = _stick_towards(tgt - p.position)
					var d := tgt.distance_to(p.position)
					var btn: String = {"pass": "A", "through": "Y", "lob": "X", "cross": "X"}[best["kind"]]
					# the gauge sets the distance (manual passing): hold for the right length
					var pk: String = {"pass": "pass", "through": "through", "lob": "lob", "cross": "cross"}[best["kind"]]
					var pw := HumanController.power_for_distance(pk, d)
					_press(btn, maxf(pw * HumanController.CHARGE_TIME, 0.06))
					log["intended_" + str(best["kind"])] = int(log.get("intended_" + str(best["kind"]), 0)) + 1
				"dribble":
					stick = _stick_towards(best["dir"])
			return
		if not h.attack_mode:
			var o = ball.owner_player
			if o != null and o.position.distance_to(p.position) < 2.2 and randf() < 0.5:
				_press("Y", 0.05)
			elif randf() < 0.2:
				_press("A", 0.05)


var scene
var thumb: Thumb
var frames := 0
var counts := {}
var problems: Array = []
var shots_dir := ""
var t0 := 0
var marker_off := 0
var delays: Array = []


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var half := float(args[0]) if args.size() > 0 else 1.0
	if args.size() > 1:
		seed(int(args[1]))
	Game.ensure_loaded()
	Game.match_cfg = {"home": 2, "away": 5, "difficulty": 1, "half_minutes": half, "human_team": 0, "night": false, "quality": 0, "lang": "ar"}
	scene = load("res://scenes/match.tscn").instantiate()
	root.add_child(scene)
	t0 = Time.get_ticks_msec()


func _process(delta: float) -> bool:
	frames += 1
	if frames == 2:
		thumb = Thumb.new()
		thumb.m = scene.m
		thumb.h = scene.m.human
		thumb.cam = scene.cam
		scene.m.human.source = thumb
		scene.m.match_event.connect(_on_event)
	if thumb == null:
		return false
	thumb.tick(delta)
	var m: Match = scene.m
	# sanity
	var cp = m.controlled_player()
	if cp == null and m.phase == Match.Phase.PLAYING:
		problems.append("no controlled player at %s" % m.clock_text())
	if scene.ind.marker.visible and cp != null:
		var mk: Vector3 = scene.ind.marker.global_position
		if Vector2(mk.x - cp.position.x, mk.z - cp.position.z).length() > 0.9:
			marker_off += 1
			if marker_off == 4:
				problems.append("marker not above the controlled player")
				print("MARKER OFF phase=%d marker=%s player=%s interp=%s state=%d name=%s" % [m.phase, str(mk), str(cp.position), str(cp.get_global_transform_interpolated().origin), cp.state, cp.display_name])
		else:
			marker_off = 0
	if m.phase == Match.Phase.HALF_TIME and m.phase_time > 1.0:
		# press the HUD's continue button
		m.continue_after_break()
		scene.hud.hide_overlay()
	if m.phase == Match.Phase.FULL_TIME:
		_report()
		return true
	if frames > 60 * 60 * 30:
		problems.append("match did not finish")
		_report()
		return true
	return false


func _on_event(kind: String, data: Dictionary) -> void:
	var pl = data.get("player")
	var m: Match = scene.m
	if kind == "kick_start" and pl != null and pl.team == 0:
		var r = data.get("receiver")
		var tg: Vector3 = data.get("target", Vector3.ZERO)
		print("[%s] HUMAN %s by %s at (%.0f,%.0f) -> %s tgt (%.0f,%.0f) stick=%s" % [m.clock_text(), data.get("kind", ""), pl.display_name, pl.position.x, pl.position.z, r.display_name if r != null else "-", tg.x, tg.z, str(thumb.stick)])
	if kind == "kick" and pl != null and pl == m.controlled_player() and thumb.last_release >= 0.0:
		var dly: float = thumb.t - thumb.last_release
		if dly < 1.0:
			delays.append(dly)
		thumb.last_release = -1.0
	if kind in ["claim", "tackle_won", "interception"] and pl != null:
		print("[%s]   %s by %s (team %d)" % [m.clock_text(), kind, pl.display_name, pl.team])
	var key := kind
	if pl != null and pl is Footballer:
		key = "%s_t%d" % [kind, pl.team]
	counts[key] = int(counts.get(key, 0)) + 1


func _report() -> void:
	var m: Match = scene.m
	var r := m.result()
	print("==== HUMAN TEST %s %d - %d %s  (%d frames, %.1f s real)" % [r["short"][0], r["score"][0], r["score"][1], r["short"][1], frames, (Time.get_ticks_msec() - t0) / 1000.0])
	for ti in 2:
		var s: Dictionary = r["stats"][ti]
		print("  %s shots %d (%d on) passes %d/%d tackles %d fouls %d" % [r["short"][ti], s["shots"], s["on_target"], s["passes_ok"], s["passes"], s["tackles"], s["fouls"]])
	print("  buttons pressed: ", thumb.log)
	if not delays.is_empty():
		var tot := 0.0
		var mx := 0.0
		for d in delays:
			tot += d
			mx = maxf(mx, d)
		print("  release -> ball contact: n=%d avg %.0f ms max %.0f ms" % [delays.size(), tot / delays.size() * 1000.0, mx * 1000.0])
	print("  events: ", counts)
	if int(counts.get("kick_t0", 0)) < 5:
		problems.append("human team barely kicked the ball")
	if problems.is_empty():
		print("HUMAN TEST OK")
	else:
		print("PROBLEMS:")
		var seen := {}
		for p in problems:
			if not seen.has(p):
				seen[p] = true
				print("  ! ", p)
