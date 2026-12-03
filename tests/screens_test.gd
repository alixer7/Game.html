extends SceneTree
## Renders screenshots of the real screens (main menu panels, match in play with
## the HUD, marker and analog arrow, pause menu) for visual checks.
##   tools/render.sh res://tests/screens_test.gd <out_dir> [lang]

var out_dir := "res://tests/results"


class FixedStick:
	var stick := Vector2(0.7, -0.5)
	var events: Array = []
	func get_stick() -> Vector2:
		return stick
	func consume_events() -> Array:
		var e := events
		events = []
		return e
	func is_held(_b: String) -> bool:
		return false


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0:
		out_dir = args[0]
	Game.ensure_loaded()
	if args.size() > 1:
		Game.settings["lang"] = args[1]
	_run.call_deferred()


func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	var path := out_dir.path_join(name + ".png")
	img.save_png(ProjectSettings.globalize_path(path) if path.begins_with("res://") else path)
	print("saved ", path)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(out_dir) if out_dir.begins_with("res://") else out_dir)
	# ---- menus
	var menu = load("res://scenes/main_menu.tscn").instantiate()
	root.add_child(menu)
	await _frames(20)
	await _shot("menu_home")
	menu.show_team_select()
	await _frames(4)
	await _shot("menu_teams")
	menu.show_settings()
	await _frames(4)
	await _shot("menu_settings")
	menu.queue_free()
	await _frames(2)
	# ---- match
	Game.match_cfg = {"home": 0, "away": 1, "difficulty": 1, "half_minutes": 4.0, "human_team": 0, "night": bool(Game.settings.get("night", false)), "quality": 1, "lang": Game.lang()}
	var scene = load("res://scenes/match.tscn").instantiate()
	root.add_child(scene)
	await _frames(5)
	await _shot("match_kickoff")
	var stick := FixedStick.new()
	scene.m.human.source = stick
	await _frames(20)
	await _shot("match_hint")
	stick.events.append(["A", true])
	await _frames(2)
	stick.events.append(["A", false])
	await _frames(150)
	await _shot("match_play_1")
	stick.stick = Vector2(-0.2, 0.9)
	await _frames(120)
	await _shot("match_play_2")
	await _frames(240)
	await _shot("match_play_3")
	scene.toggle_pause()
	await _frames(3)
	await _shot("match_pause")
	scene.toggle_pause()
	quit()
