extends Node
## Main menu: the stadium as a living backdrop (slow orbiting camera, players
## warming up) with the home / team select / settings / how-to-play panels.

var backdrop: Node3D
var cam: Camera3D
var ui: Control
var content: Control
var _orbit := 0.0
var _players: Array = []
var _ball: Ball
var _click: AudioStreamPlayer


func _ready() -> void:
	Game.ensure_loaded()
	AnimLib.ensure_loaded()
	_build_backdrop()
	var layer := CanvasLayer.new()
	add_child(layer)
	ui = Control.new()
	ui.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	layer.add_child(ui)
	var shade := ColorRect.new()
	shade.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	shade.color = Color(0.0, 0.02, 0.06, 0.35)
	shade.mouse_filter = Control.MOUSE_FILTER_IGNORE
	ui.add_child(shade)
	_click = AudioStreamPlayer.new()
	_click.stream = load("res://assets/audio/ui_click.wav")
	_click.volume_db = linear_to_db(maxf(0.001, float(Game.settings["sfx"]))) - 6.0
	add_child(_click)
	show_home()


# =====================================================================
# backdrop
# =====================================================================

func _build_backdrop() -> void:
	backdrop = Node3D.new()
	add_child(backdrop)
	var st := Stadium.new()
	backdrop.add_child(st)
	st.build(bool(Game.settings["night"]), int(Game.settings["quality"]))
	if st.has_method("build_stands"):
		st.build_stands(int(Game.settings["quality"]), {})
	_ball = Ball.make()
	backdrop.add_child(_ball)
	_ball.place(Vector3(0.0, Ball.RADIUS, 0.0))
	var kits := [TeamsDB.parse_kit(TeamsDB.info(int(Game.settings["home"]))["home"]), TeamsDB.parse_kit(TeamsDB.info(int(Game.settings["away"]))["away"])]
	for i in 4:
		var p := Footballer.new()
		backdrop.add_child(p)
		var data := {"role": "CM", "number": [10, 8, 9, 7][i], "name": "", "head": "A" if i % 2 == 0 else "B", "stats": {}}
		p.setup(i % 2, i, data, kits[i % 2], _ball, null)
		var ang := TAU * float(i) / 4.0 + 0.4
		var pos := Vector3(cos(ang), 0.0, sin(ang)) * 3.2
		p.teleport(pos, atan2(-pos.x, -pos.z))
		_players.append(p)
	cam = Camera3D.new()
	cam.physics_interpolation_mode = Node.PHYSICS_INTERPOLATION_MODE_OFF
	cam.fov = 42.0
	cam.far = 600.0
	backdrop.add_child(cam)
	cam.current = true


func _process(delta: float) -> void:
	_orbit += delta * 0.05
	var r := 26.0
	var p := Vector3(cos(_orbit) * r, 6.5 + sin(_orbit * 0.7) * 1.5, sin(_orbit) * r)
	cam.global_transform = Transform3D(Basis.IDENTITY, p).looking_at(Vector3(0, 1.0, 0), Vector3.UP)


func _physics_process(dt: float) -> void:
	for pl in _players:
		(pl as Footballer).physics_tick(dt)


# =====================================================================
# panels
# =====================================================================

func _clear() -> Control:
	if content != null:
		content.queue_free()
	content = Control.new()
	content.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	content.mouse_filter = Control.MOUSE_FILTER_IGNORE
	ui.add_child(content)
	return content


func _clicked() -> void:
	_click.play()


func _btn(text: String, cb: Callable, size := Vector2(380, 70), primary := false) -> Button:
	var b := UIKit.button(text, size, primary, 28)
	b.pressed.connect(func():
		_clicked()
		cb.call())
	return b


func show_home() -> void:
	var c := _clear()
	var col := VBoxContainer.new()
	col.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	col.alignment = BoxContainer.ALIGNMENT_CENTER
	col.add_theme_constant_override("separation", 12)
	c.add_child(col)
	var title := UIKit.outlined(UIKit.label("KORA PRO", 104, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "title"), 12)
	col.add_child(title)
	var sub := UIKit.outlined(UIKit.label("كورة برو  ·  " + Game.t("subtitle"), 28, UIKit.TEXT), 6)
	col.add_child(sub)
	var spacer := Control.new()
	spacer.custom_minimum_size = Vector2(0, 18)
	col.add_child(spacer)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 14)
	var cc := CenterContainer.new()
	cc.add_child(v)
	col.add_child(cc)
	v.add_child(_btn(Game.t("play"), show_team_select, Vector2(400, 76), true))
	v.add_child(_btn(Game.t("settings"), show_settings, Vector2(400, 68)))
	v.add_child(_btn(Game.t("how_to"), show_how_to, Vector2(400, 68)))
	if OS.get_name() not in ["iOS", "Web"]:
		v.add_child(_btn(Game.t("quit"), func(): get_tree().quit(), Vector2(400, 68)))


func show_team_select() -> void:
	var c := _clear()
	var root := VBoxContainer.new()
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.add_theme_constant_override("separation", 10)
	root.offset_left = 40
	root.offset_right = -40
	root.offset_top = 24
	root.offset_bottom = -20
	c.add_child(root)
	var cards := HBoxContainer.new()
	cards.alignment = BoxContainer.ALIGNMENT_CENTER
	cards.add_theme_constant_override("separation", 26)
	root.add_child(cards)
	cards.add_child(_team_card("home"))
	var vs := UIKit.outlined(UIKit.label(Game.t("vs"), 44, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "title"), 8)
	vs.custom_minimum_size = Vector2(90, 0)
	cards.add_child(vs)
	cards.add_child(_team_card("away"))
	var opts := HBoxContainer.new()
	opts.alignment = BoxContainer.ALIGNMENT_CENTER
	opts.add_theme_constant_override("separation", 26)
	root.add_child(opts)
	var col1 := VBoxContainer.new()
	var col2 := VBoxContainer.new()
	opts.add_child(col1)
	opts.add_child(col2)
	col1.add_child(_setting_stepper("difficulty", func(): return Game.t("diff_%d" % int(Game.settings["difficulty"])), func(d): Game.settings["difficulty"] = wrapi(int(Game.settings["difficulty"]) + d, 0, 4), 520.0))
	col1.add_child(_setting_stepper("half_length", func(): return "%d %s" % [int(Game.settings["half_minutes"]), Game.t("minutes")], func(d):
		var opts_m := [2, 3, 4, 5, 6, 8, 10, 15, 20, 45]
		var i := opts_m.find(int(Game.settings["half_minutes"]))
		Game.settings["half_minutes"] = opts_m[clampi((i if i >= 0 else 2) + d, 0, opts_m.size() - 1)], 520.0))
	col2.add_child(_setting_stepper("time_of_day", func(): return Game.t("night" if bool(Game.settings["night"]) else "day"), func(_d): Game.settings["night"] = not bool(Game.settings["night"]), 520.0))
	var bottom := HBoxContainer.new()
	bottom.alignment = BoxContainer.ALIGNMENT_CENTER
	bottom.add_theme_constant_override("separation", 20)
	col2.add_child(bottom)
	bottom.add_child(_btn(Game.t("back"), func():
		Game.save_settings()
		show_home(), Vector2(200, 64)))
	bottom.add_child(_btn(Game.t("kick_off"), func():
		Game.save_settings()
		Game.start_match(Game.build_match_cfg()), Vector2(300, 64), true))


func _team_card(which: String) -> Control:
	var key := "home" if which == "home" else "away"
	var side := 0 if which == "home" else 1
	var pn := UIKit.panel(UIKit.BG, 22)
	pn.custom_minimum_size = Vector2(560, 360)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 6)
	pn.add_child(v)
	var you := int(Game.settings["side"]) == side
	var head := HBoxContainer.new()
	head.layout_direction = Control.LAYOUT_DIRECTION_LTR
	v.add_child(head)
	var hl := UIKit.label(Game.t(which), 24, UIKit.TEXT_DIM, HORIZONTAL_ALIGNMENT_LEFT)
	hl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(hl)
	var ctrl := UIKit.button(Game.t("you") if you else Game.t("cpu"), Vector2(150, 46), you, 22)
	ctrl.pressed.connect(func():
		_clicked()
		Game.settings["side"] = side
		show_team_select())
	head.add_child(ctrl)
	var ti := int(Game.settings[key])
	var inf := TeamsDB.info(ti)
	var row := HBoxContainer.new()
	row.layout_direction = Control.LAYOUT_DIRECTION_LTR
	row.alignment = BoxContainer.ALIGNMENT_CENTER
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var prev := UIKit.button("<", Vector2(64, 150), false, 34)
	prev.text_direction = Control.TEXT_DIRECTION_LTR
	prev.pressed.connect(func(): _cycle_team(key, -1))
	row.add_child(prev)
	var kit := KitIcon.new()
	kit.kit = TeamsDB.parse_kit(inf["home" if which == "home" else "away"])
	kit.custom_minimum_size = Vector2(180, 170)
	row.add_child(kit)
	var next := UIKit.button(">", Vector2(64, 150), false, 34)
	next.text_direction = Control.TEXT_DIRECTION_LTR
	next.pressed.connect(func(): _cycle_team(key, 1))
	row.add_child(next)
	v.add_child(UIKit.label(Game.team_name(ti), 34, UIKit.TEXT))
	var stars := "★".repeat(clampi(int(round((float(inf["ovr"]) - 68.0) / 4.0)), 1, 5))
	var info_l := UIKit.label("%s   ·   %s   ·   %s %d" % [inf["short"], inf["form"], stars, int(inf["ovr"])], 22, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "num")
	info_l.add_theme_font_override("font", UIKit.font("ar"))
	v.add_child(info_l)
	return pn


func _cycle_team(key: String, d: int) -> void:
	_clicked()
	var other := "away" if key == "home" else "home"
	var n := TeamsDB.count()
	var v := wrapi(int(Game.settings[key]) + d, 0, n)
	if v == int(Game.settings[other]):
		v = wrapi(v + d, 0, n)
	Game.settings[key] = v
	show_team_select()


func _setting_stepper(title_key: String, value_fn: Callable, change_fn: Callable, width := 560.0) -> Control:
	var holder := HBoxContainer.new()
	holder.layout_direction = Control.LAYOUT_DIRECTION_LTR
	var row := UIKit.stepper(Game.t(title_key), value_fn.call(), func(d):
		_clicked()
		change_fn.call(d)
		(holder.get_child(0).get_node("Value") as Label).text = value_fn.call(), width)
	holder.add_child(row)
	return holder


func show_settings() -> void:
	var c := _clear()
	var pn := UIKit.panel()
	var center := CenterContainer.new()
	center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	center.add_child(pn)
	c.add_child(center)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 10)
	pn.add_child(v)
	v.add_child(UIKit.label(Game.t("settings"), 34, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "ar" if Game.is_ar() else "title"))
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 40)
	grid.add_theme_constant_override("v_separation", 6)
	v.add_child(grid)
	grid.add_child(_setting_stepper("language", func(): return "العربية" if Game.is_ar() else "English", func(_d):
		Game.settings["lang"] = "en" if Game.is_ar() else "ar"
		Game.save_settings()
		show_settings.call_deferred(), 540.0))
	grid.add_child(_setting_stepper("camera", func(): return Game.t("cam_%d" % int(Game.settings["camera"])), func(d): Game.settings["camera"] = wrapi(int(Game.settings["camera"]) + d, 0, 3), 540.0))
	grid.add_child(_setting_stepper("quality", func(): return Game.t("q_%d" % int(Game.settings["quality"])), func(d): Game.settings["quality"] = clampi(int(Game.settings["quality"]) + d, 0, 2), 540.0))
	grid.add_child(_setting_stepper("auto_switch", func(): return Game.t("on" if bool(Game.settings["auto_switch"]) else "off"), func(_d): Game.settings["auto_switch"] = not bool(Game.settings["auto_switch"]), 540.0))
	grid.add_child(_setting_stepper("controls_size", func(): return "%d%%" % roundi(float(Game.settings["controls_size"]) * 100.0), func(d): Game.settings["controls_size"] = clampf(float(Game.settings["controls_size"]) + d * 0.1, 0.7, 1.4), 540.0))
	grid.add_child(_setting_stepper("controls_opacity", func(): return "%d%%" % roundi(float(Game.settings["controls_opacity"]) * 100.0), func(d): Game.settings["controls_opacity"] = clampf(float(Game.settings["controls_opacity"]) + d * 0.1, 0.3, 1.0), 540.0))
	grid.add_child(_setting_stepper("sfx", func(): return "%d%%" % roundi(float(Game.settings["sfx"]) * 100.0), func(d): Game.settings["sfx"] = clampf(float(Game.settings["sfx"]) + d * 0.1, 0.0, 1.0), 540.0))
	grid.add_child(_setting_stepper("crowd", func(): return "%d%%" % roundi(float(Game.settings["crowd"]) * 100.0), func(d): Game.settings["crowd"] = clampf(float(Game.settings["crowd"]) + d * 0.1, 0.0, 1.0), 540.0))
	grid.add_child(_setting_stepper("haptics", func(): return Game.t("on" if bool(Game.settings["haptics"]) else "off"), func(_d): Game.settings["haptics"] = not bool(Game.settings["haptics"]), 540.0))
	var b := _btn(Game.t("back"), func():
		Game.save_settings()
		show_home(), Vector2(260, 62), true)
	var bc := CenterContainer.new()
	bc.add_child(b)
	v.add_child(bc)


func show_how_to() -> void:
	var c := _clear()
	var pn := UIKit.panel()
	pn.custom_minimum_size = Vector2(1200, 0)
	var center := CenterContainer.new()
	center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	center.add_child(pn)
	c.add_child(center)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	pn.add_child(v)
	v.add_child(UIKit.label(Game.t("how_to"), 34, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "ar" if Game.is_ar() else "title"))
	var txt := UIKit.label(Game.t("how_to_text"), 21, UIKit.TEXT, HORIZONTAL_ALIGNMENT_RIGHT if Game.is_ar() else HORIZONTAL_ALIGNMENT_LEFT)
	txt.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	txt.vertical_alignment = VERTICAL_ALIGNMENT_TOP
	txt.custom_minimum_size = Vector2(1090, 0)
	# the guide is longer than the screen is tall: it scrolls
	var sc := ScrollContainer.new()
	sc.custom_minimum_size = Vector2(1120, 440)
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.add_child(txt)
	v.add_child(sc)
	var bc := CenterContainer.new()
	bc.add_child(_btn(Game.t("back"), show_home, Vector2(260, 62), true))
	v.add_child(bc)


func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_GO_BACK_REQUEST:
		show_home()
