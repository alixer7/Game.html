class_name SettingsPanel
extends PanelContainer
## Settings: graphics quality, camera & combat assist, audio, interface.
## Every change is applied and saved immediately (Settings emits settings_changed).

signal closed

static func open(parent: Control) -> SettingsPanel:
	var p := SettingsPanel.new()
	parent.add_child(p)
	return p

func _ready() -> void:
	Game.ui_block(1)
	theme = UiTheme.theme()
	set_anchors_preset(Control.PRESET_CENTER)
	custom_minimum_size = Vector2(860, 560)
	position = (get_viewport_rect().size - custom_minimum_size) * 0.5
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 10)
	add_child(v)
	var head := HBoxContainer.new()
	v.add_child(head)
	var t := Label.new()
	t.text = "Settings"
	UiTheme.style_label(t, 34, UiTheme.GOLD, true)
	t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(t)
	var close := Button.new()
	close.text = "Done"
	close.custom_minimum_size = Vector2(140, 52)
	close.pressed.connect(_close)
	head.add_child(close)
	var tabs := TabContainer.new()
	tabs.size_flags_vertical = Control.SIZE_EXPAND_FILL
	tabs.add_theme_font_size_override("font_size", 22)
	v.add_child(tabs)
	# --- graphics ---
	var g := _page(tabs, "Graphics")
	var qrow := HBoxContainer.new()
	qrow.add_theme_constant_override("separation", 10)
	g.add_child(_label("Quality preset"))
	g.add_child(qrow)
	var group := ButtonGroup.new()
	for q in ["low", "medium", "high", "ultra"]:
		var b := Button.new()
		b.text = q.capitalize()
		b.toggle_mode = true
		b.button_group = group
		b.custom_minimum_size = Vector2(150, 54)
		b.button_pressed = Settings.get_value("quality") == q
		b.pressed.connect(func() -> void:
			Settings.set_value("quality", q)
			Settings.apply_viewport(get_viewport()))
		qrow.add_child(b)
	g.add_child(_hint("Low: 30 fps cap, reduced resolution, shorter view and crowd.  High: tuned for flagship phones at 60 fps."))
	_toggle(g, "Show FPS counter", "show_fps")
	# --- controls ---
	var c := _page(tabs, "Controls")
	_slider(c, "Camera sensitivity", "camera_sensitivity", 0.3, 2.5, 0.05)
	_slider(c, "Camera distance", "camera_distance", 0.7, 1.5, 0.05)
	_toggle(c, "Invert camera Y", "camera_invert_y")
	_slider(c, "Combat assist (aim & target help)", "combat_assist", 0.0, 1.0, 0.05)
	_toggle(c, "Auto lock-on when attacked", "auto_lock")
	_toggle(c, "Vibration", "vibration")
	# --- audio ---
	var a := _page(tabs, "Audio")
	_slider(a, "Master", "master_volume", 0.0, 1.0, 0.02)
	_slider(a, "Music", "music_volume", 0.0, 1.0, 0.02)
	_slider(a, "Effects", "sfx_volume", 0.0, 1.0, 0.02)
	_slider(a, "Ambience", "ambience_volume", 0.0, 1.0, 0.02)
	# --- interface ---
	var u := _page(tabs, "Interface")
	_slider(u, "Touch button opacity", "ui_opacity", 0.2, 1.0, 0.05)
	_slider(u, "Touch button size", "ui_scale", 0.7, 1.4, 0.05)
	_toggle(u, "Always show touch controls", "force_touch_ui")
	_toggle(u, "Subtitles", "subtitles")

func _page(tabs: TabContainer, title: String) -> VBoxContainer:
	var sc := ScrollContainer.new()
	sc.name = title
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	tabs.add_child(sc)
	var v := VBoxContainer.new()
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	v.add_theme_constant_override("separation", 14)
	sc.add_child(v)
	return v

func _label(text: String) -> Label:
	var l := Label.new()
	l.text = text
	UiTheme.style_label(l, 22, UiTheme.CREAM)
	return l

func _hint(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	UiTheme.style_label(l, 17, UiTheme.CREAM.darkened(0.3))
	return l

func _slider(parent: Control, text: String, key: String, mn: float, mx: float, step: float) -> void:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 16)
	var l := _label(text)
	l.custom_minimum_size = Vector2(330, 0)
	row.add_child(l)
	var s := HSlider.new()
	s.min_value = mn
	s.max_value = mx
	s.step = step
	s.value = float(Settings.get_value(key, mn))
	s.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	s.custom_minimum_size = Vector2(0, 44)
	var val := _label("%.2f" % s.value)
	val.custom_minimum_size = Vector2(70, 0)
	s.value_changed.connect(func(x: float) -> void:
		val.text = "%.2f" % x
		Settings.set_value(key, x))
	row.add_child(s)
	row.add_child(val)
	parent.add_child(row)

func _toggle(parent: Control, text: String, key: String) -> void:
	var b := CheckButton.new()
	b.text = text
	b.add_theme_font_size_override("font_size", 22)
	b.button_pressed = bool(Settings.get_value(key, false))
	b.toggled.connect(func(on: bool) -> void: Settings.set_value(key, on))
	parent.add_child(b)

func _close() -> void:
	closed.emit()
	queue_free()

func _exit_tree() -> void:
	Game.ui_block(-1)
