extends SceneTree
## Screenshots of the on-screen controls in the real match screen, driven through
## real touch events: attack (idle, PASS flicked up while charging), defence
## (PRESS flicked up = team pressure) and the plain-glass low quality version.
##   tools/render.sh res://tests/screens_controls.gd <out_dir> [lang]

var out_dir := "res://tests/results"
var scene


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


func _touch(idx: int, pos: Vector2, pressed: bool) -> void:
	var e := InputEventScreenTouch.new()
	e.index = idx
	e.position = pos
	e.pressed = pressed
	Input.parse_input_event(e)


func _drag(idx: int, pos: Vector2, rel: Vector2) -> void:
	var e := InputEventScreenDrag.new()
	e.index = idx
	e.position = pos
	e.relative = rel
	Input.parse_input_event(e)


## puts the ball at p's feet
func _give(p: Footballer) -> void:
	var m: Match = scene.m
	m.ball.place(p.position + p.forward() * 0.45)
	m.actions.claim(p, p.forward())
	m.ball.vel = Vector3.ZERO


func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(out_dir) if out_dir.begins_with("res://") else out_dir)
	Game.match_cfg = {"home": 0, "away": 1, "difficulty": 1, "half_minutes": 4.0, "human_team": 0, "night": false, "quality": 1, "lang": Game.lang()}
	scene = load("res://scenes/match.tscn").instantiate()
	root.add_child(scene)
	var tc: TouchControls = scene.touch
	var m: Match = scene.m
	await _frames(60)
	# kick off with a tap on PASS
	var a_pos: Vector2 = tc._layout["A"][0]
	_touch(1, a_pos, true)
	await _frames(3)
	_touch(1, a_pos, false)
	await _frames(90)
	await _shot("controls_attack")
	# PASS held and dragged upwards: lofted pass, gauge filling
	_give(m.human.player)
	await _frames(2)
	_touch(1, a_pos, true)
	await _frames(4)
	for i in 6:
		var p := a_pos + Vector2(4.0, -10.0 * (i + 1))
		_drag(1, p, Vector2(0.7, -10.0))
		await _frames(1)
	await _frames(14)
	print("A shows: ", tc.live_action("A"), "  charging: ", m.human.charging, "  power: %.2f" % m.human.power, "  aim: ", m.human.aim.get("kind", "-"))
	await _shot("controls_flick_pass")
	_touch(1, a_pos + Vector2(24.0, -60.0), false)
	await _frames(30)
	# defence: an opponent has the ball
	var opp: Footballer = m.teams[1].players[9]
	var me: Footballer = m.human.player
	opp.teleport(me.position + Vector3(16.0, 0.0, 4.0), -PI * 0.5)
	_give(opp)
	await _frames(12)
	await _shot("controls_defence")
	var y_pos: Vector2 = tc._layout["Y"][0]
	_touch(2, y_pos, true)
	await _frames(3)
	for i in 5:
		_drag(2, y_pos + Vector2(-3.0, -11.0 * (i + 1)), Vector2(-0.6, -11.0))
		await _frames(1)
	await _frames(2)
	print("Y shows: ", tc.live_action("Y"), "  pressure: ", m.human.pressure)
	await _shot("controls_flick_press")
	_touch(2, y_pos + Vector2(-15.0, -55.0), false)
	await _frames(4)
	# low graphics quality: plain tinted glass
	tc._glass.material.shader = load("res://assets/shaders/glass_button_flat.gdshader")
	await _frames(4)
	await _shot("controls_flat")
	quit()
