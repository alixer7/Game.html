extends SceneTree
## Runs every kind of restart many times (AI teams) and checks that each one is
## taken in reasonable time, plus outcome statistics (e.g. penalty conversion).
## usage: godot --headless --path . -s res://tests/setpiece_test.gd -- [reps] [seed]

var m: Match
var results := {}
var problems: Array = []


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var reps := int(args[0]) if args.size() > 0 else 10
	if args.size() > 1:
		seed(int(args[1]))
	m = Match.new()
	root.add_child(m)
	m.setup({"home": 0, "away": 1, "difficulty": 2, "half_minutes": 30.0, "human_team": -1, "quality": 0})
	m.set_physics_process(false)
	m.start_match()
	_step(60)
	var kinds := ["penalty", "free_kick", "free_kick_far", "corner", "goal_kick", "throw_in", "kickoff"]
	for kind in kinds:
		for i in reps:
			_run(kind, i)
	for k in results:
		print("%-14s %s" % [k, str(results[k])])
	if problems.is_empty():
		print("SET PIECES OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _step(n: int) -> void:
	for i in n:
		m._physics_process(1.0 / 60.0)


func _run(kind: String, i: int) -> void:
	var team := i % 2
	var t: Team = m.teams[team]
	var dir := float(t.attack_dir)
	var pos := Vector3.ZERO
	var type := kind
	match kind:
		"penalty":
			pos = Pitch.penalty_spot(int(dir))
		"free_kick":
			pos = Vector3((Pitch.HALF_LENGTH - 22.0) * dir, 0.0, randf_range(-10.0, 10.0))
		"free_kick_far":
			type = "free_kick"
			pos = Vector3(randf_range(-20.0, 10.0) * dir, 0.0, randf_range(-25.0, 25.0))
		"corner":
			pos = Vector3(Pitch.HALF_LENGTH * dir, 0.0, Pitch.HALF_WIDTH * (1.0 if i % 4 < 2 else -1.0))
		"goal_kick":
			pos = Vector3(-(Pitch.HALF_LENGTH - 5.5) * dir, 0.0, 3.0)
		"throw_in":
			pos = Vector3(randf_range(-40.0, 40.0), 0.0, Pitch.HALF_WIDTH * (1.0 if i % 4 < 2 else -1.0))
		"kickoff":
			pos = Vector3.ZERO
	# reset the score so a goal is easy to detect
	var s0: Array = [m.teams[0].score, m.teams[1].score]
	m._begin_restart({"type": type, "team": team, "pos": pos})
	var ticks := 0
	while m.phase == Match.Phase.SET_PIECE and ticks < 60 * 15:
		_step(1)
		ticks += 1
	var rec: Dictionary = results.get(kind, {"n": 0, "taken": 0, "avg_s": 0.0, "goals": 0, "saves": 0})
	rec["n"] += 1
	if m.phase == Match.Phase.SET_PIECE:
		problems.append("%s #%d not taken (taker %s state %d pos %s ball %s)" % [kind, i, m.set_piece.taker.display_name, m.set_piece.taker.state, str(m.set_piece.taker.position), str(m.ball.position)])
		m._set_phase(Match.Phase.PLAYING)
	else:
		rec["taken"] += 1
		rec["avg_s"] = snappedf((float(rec["avg_s"]) * (rec["taken"] - 1) + ticks / 60.0) / rec["taken"], 0.01)
	# watch the outcome for 4 s
	var saves0: int = m.stats[1 - team]["saves"]
	for k in 240:
		_step(1)
		if m.phase != Match.Phase.PLAYING:
			break
	if m.teams[team].score > s0[team]:
		rec["goals"] += 1
	if m.stats[1 - team]["saves"] > saves0:
		rec["saves"] += 1
	results[kind] = rec
	# get back to a neutral state
	for k in 60 * 12:
		if m.phase == Match.Phase.PLAYING:
			break
		_step(1)
