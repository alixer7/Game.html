extends SceneTree
## Goal celebration and half-time panel screenshots.
##   tools/render.sh res://tests/screens_events.gd <out_dir>
var out_dir := "res://tests/results"


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0:
		out_dir = args[0]
	Game.ensure_loaded()
	_run.call_deferred()


func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(out_dir.path_join(name + ".png"))
	print("saved ", name)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _run() -> void:
	Game.match_cfg = {"home": 3, "away": 11, "difficulty": 1, "half_minutes": 4.0, "human_team": 0, "night": false, "quality": 1, "lang": Game.lang()}
	var scene = load("res://scenes/match.tscn").instantiate()
	root.add_child(scene)
	var m: Match = scene.m
	m.human.source = null
	await _frames(10)
	m.set_piece.request_take(m.set_piece._ai_take)
	await _frames(200)
	# a goal for the human team, scored by its striker
	var st: Footballer = m.teams[0].players[9]
	m.ball.touch(st)
	m._goal(1)
	await _frames(45)
	await _shot("event_goal")
	await _frames(150)
	await _shot("event_celebration")
	m._end_half()
	await _frames(20)
	await _shot("event_half_time")
	quit()
