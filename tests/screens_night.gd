extends SceneTree
## Night match + close camera screenshots (visual check of lighting, models and
## animation).  tools/render.sh res://tests/screens_night.gd <out_dir>

var out_dir := "res://tests/results"


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0:
		out_dir = args[0]
	Game.ensure_loaded()
	Game.settings["lang"] = "en"
	_run.call_deferred()


func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(out_dir.path_join(name + ".png"))
	print("saved ", name)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _run() -> void:
	Game.match_cfg = {"home": 2, "away": 5, "difficulty": 1, "half_minutes": 4.0, "human_team": -1, "night": true, "quality": 2, "lang": "en"}
	var scene = load("res://scenes/match.tscn").instantiate()
	root.add_child(scene)
	await _frames(240)
	await _shot("night_broadcast")
	scene.cam.mode = CameraRig.Mode.CLOSE
	scene.cam.snap()
	await _frames(90)
	await _shot("night_close")
	await _frames(120)
	await _shot("night_close_2")
	quit()
