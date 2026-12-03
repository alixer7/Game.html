extends Node3D
## The match screen: builds the match from Game.match_cfg and wires together the
## broadcast camera, the on-pitch indicators, HUD, touch controls and audio.

var m: Match
var cam: CameraRig
var ind: Indicators
var hud: MatchHUD
var touch: TouchControls
var audio: MatchAudio
var ui_layer: CanvasLayer
var cfg: Dictionary = {}
var paused := false


func _ready() -> void:
	Game.ensure_loaded()
	cfg = Game.match_cfg if not Game.match_cfg.is_empty() else Game.build_match_cfg()
	m = Match.new()
	m.name = "Match"
	add_child(m)
	m.setup(cfg)
	m.auto_continue = m.human == null
	cam = CameraRig.new()
	cam.name = "Camera"
	add_child(cam)
	cam.setup(m, int(Game.settings["camera"]))
	ui_layer = CanvasLayer.new()
	ui_layer.process_mode = Node.PROCESS_MODE_ALWAYS
	add_child(ui_layer)
	touch = TouchControls.new()
	touch.lang = Game.lang()
	touch.opacity = float(Game.settings["controls_opacity"])
	touch.size_scale = float(Game.settings["controls_size"])
	touch.haptics = bool(Game.settings["haptics"])
	touch.blur = int(cfg.get("quality", Game.settings["quality"])) > 0
	touch.human = m.human
	hud = MatchHUD.new()
	ui_layer.add_child(hud)
	hud.setup(m, cam)
	ui_layer.add_child(touch)
	touch.visible = m.human != null
	if m.human != null:
		m.human.source = touch
		m.human.camera = cam
		m.human.auto_switch = bool(Game.settings["auto_switch"])
	ind = Indicators.new()
	ind.name = "Indicators"
	add_child(ind)
	ind.setup(m, m.human)
	audio = MatchAudio.new()
	audio.name = "Audio"
	add_child(audio)
	audio.setup(m)
	m.phase_changed.connect(_on_phase)
	touch.pause_pressed.connect(toggle_pause)
	hud.resume_requested.connect(toggle_pause)
	hud.restart_requested.connect(func(): Game.start_match(cfg))
	hud.quit_requested.connect(func(): Game.goto_menu())
	m.start_match()
	cam.snap()


func _on_phase(p: int) -> void:
	if p == Match.Phase.SET_PIECE:
		# players were just moved into position behind the fade: cut the camera
		cam.snap()
		touch.reset()
	if p in [Match.Phase.HALF_TIME, Match.Phase.FULL_TIME]:
		touch.reset()
		touch.visible = false
	elif m.human != null and not paused:
		touch.visible = true
	if p == Match.Phase.FULL_TIME:
		Game.last_result = m.result()


func toggle_pause() -> void:
	if m.phase in [Match.Phase.HALF_TIME, Match.Phase.FULL_TIME]:
		return
	paused = not paused
	get_tree().paused = paused
	touch.reset()
	touch.visible = not paused and m.human != null
	if paused:
		hud.show_pause()
		audio.set_paused(true)
	else:
		hud.hide_overlay()
		audio.set_paused(false)


func _notification(what: int) -> void:
	match what:
		NOTIFICATION_WM_GO_BACK_REQUEST:
			toggle_pause()
		NOTIFICATION_APPLICATION_PAUSED, NOTIFICATION_APPLICATION_FOCUS_OUT:
			if not paused and m != null and m.phase not in [Match.Phase.HALF_TIME, Match.Phase.FULL_TIME]:
				toggle_pause()
