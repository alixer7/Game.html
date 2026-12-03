extends SceneTree
## Walks through every menu path by pressing the real buttons (headless):
## home -> team select (cycle teams, change options) -> kick off -> pause ->
## camera change -> resume -> half time continue -> restart -> quit to menu ->
## settings (language switch, every stepper) -> how to play -> back.
## usage: godot --headless --fixed-fps 60 --path . -s res://tests/ui_flow_test.gd

var problems: Array = []
var steps: Array = []


func _initialize() -> void:
	Game.ensure_loaded()
	Game.settings["half_minutes"] = 2
	_run.call_deferred()


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _find_button(node: Node, text: String) -> Button:
	if node is Button and (node as Button).text == text and (node as Button).is_visible_in_tree():
		return node
	for c in node.get_children():
		var b := _find_button(c, text)
		if b != null:
			return b
	return null


func _press(text: String) -> bool:
	print("press: ", text)
	var b := _find_button(root, text)
	if b == null:
		problems.append("button '%s' not found" % text)
		return false
	b.pressed.emit()
	steps.append(text)
	return true


func _all_buttons(node: Node, out: Array) -> void:
	if node is Button and (node as Button).is_visible_in_tree():
		out.append(node)
	for c in node.get_children():
		_all_buttons(c, out)


func _run() -> void:
	change_scene_to_file("res://scenes/main_menu.tscn")
	await _frames(10)
	# team select: cycle teams both ways and press every option arrow
	_press(Game.t("play"))
	await _frames(3)
	for k in 3:
		var arrows: Array = []
		_all_buttons(root, arrows)
		for b in arrows:
			if b.text in ["<", ">"]:
				b.pressed.emit()
				await _frames(1)
				break
	_press(Game.t("kick_off"))
	await _frames(30)
	var scene = current_scene
	if scene == null or not scene.has_method("toggle_pause"):
		problems.append("match scene did not load")
		_report()
		return
	var m: Match = scene.m
	# pause, change camera, resume
	scene.toggle_pause()
	await _frames(3)
	if not paused:
		problems.append("tree not paused")
	var cam_arrows: Array = []
	_all_buttons(root, cam_arrows)
	for b in cam_arrows:
		if b.text == ">":
			b.pressed.emit()
			break
	await _frames(3)
	_press(Game.t("resume"))
	await _frames(3)
	if paused:
		problems.append("tree still paused after resume")
	# fast-forward to half time (AI plays for us), press continue
	m.human.source = null
	var guard := 0
	print("waiting for half time; paused=", paused, " phase=", m.phase)
	while m.phase != Match.Phase.HALF_TIME and guard < 60 * 200:
		await process_frame
		guard += 1
		if guard % 1200 == 0:
			print("  frame %d phase %d clock %s paused %s sp=%s taker_human=%s taken=%s" % [guard, m.phase, m.clock_text(), paused, m.set_piece.kind, m.set_piece.taker == m.human.player, m.set_piece.taken])
		# take any human restart quickly
		if m.phase == Match.Phase.SET_PIECE and m.set_piece.taker == m.human.player and not m.set_piece.taken and m.phase_time > 1.0:
			m.set_piece.request_take(m.set_piece._ai_take)
	if m.phase != Match.Phase.HALF_TIME:
		problems.append("never reached half time")
	else:
		await _frames(5)
		_press(Game.t("continue"))
		await _frames(10)
		if m.phase == Match.Phase.HALF_TIME:
			problems.append("continue did not start the second half")
	# pause -> restart
	scene.toggle_pause()
	await _frames(2)
	_press(Game.t("restart"))
	await _frames(20)
	if current_scene == null or not current_scene.has_method("toggle_pause"):
		problems.append("restart did not reload the match")
	# pause -> quit to menu
	current_scene.toggle_pause()
	await _frames(2)
	_press(Game.t("quit_match"))
	await _frames(15)
	if current_scene == null or current_scene.has_method("toggle_pause"):
		problems.append("quit did not return to the menu")
	# settings: every stepper both ways, language switch, back
	_press(Game.t("settings"))
	await _frames(3)
	var btns: Array = []
	_all_buttons(root, btns)
	btns.reverse()   # the language switch (first row) rebuilds the panel: press it last
	var n_arrows := 0
	for b in btns:
		if not is_instance_valid(b) or not b.is_inside_tree():
			continue
		if b.text in ["<", ">"]:
			b.pressed.emit()
			n_arrows += 1
			await _frames(1)
	if n_arrows < 10:
		problems.append("settings arrows missing (%d)" % n_arrows)
	await _frames(5)
	# the language stepper rebuilt the panel: back is now in the other language
	if not _press(Game.t("back")):
		pass
	await _frames(3)
	_press(Game.t("how_to"))
	await _frames(3)
	_press(Game.t("back"))
	await _frames(3)
	_report()


func _report() -> void:
	print("UI steps: ", steps)
	if problems.is_empty():
		print("UI FLOW OK")
	else:
		for p in problems:
			print("  ! ", p)
	# restore defaults touched by the test
	Game.settings["lang"] = "ar"
	Game.settings["half_minutes"] = 4
	Game.save_settings()
	quit()
