class_name LayoutEditor
extends Control
## Touch control layout editor: drag any button to move it, use the size slider
## for the selected button, set global opacity, reset to defaults.
## Saved as Settings.button_layout[id] = {pos (screen fraction), scale}.

var _layout := {}
var _sel := ""
var _drag := false
var _size_slider: HSlider
var _sel_label: Label

static func open(parent: Control) -> LayoutEditor:
	var e := LayoutEditor.new()
	parent.add_child(e)
	return e

func _ready() -> void:
	Game.ui_block(1)
	theme = UiTheme.theme()
	set_anchors_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_STOP
	_layout = (Settings.get_value("button_layout", {}) as Dictionary).duplicate(true)
	var bar := PanelContainer.new()
	bar.position = Vector2(get_viewport_rect().size.x * 0.5 - 430, 16)
	bar.custom_minimum_size = Vector2(860, 0)
	add_child(bar)
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 14)
	bar.add_child(row)
	_sel_label = Label.new()
	_sel_label.text = "Drag a button"
	_sel_label.custom_minimum_size = Vector2(170, 0)
	row.add_child(_sel_label)
	_size_slider = HSlider.new()
	_size_slider.min_value = 0.6
	_size_slider.max_value = 1.6
	_size_slider.step = 0.05
	_size_slider.value = 1.0
	_size_slider.custom_minimum_size = Vector2(200, 44)
	_size_slider.value_changed.connect(func(v: float) -> void:
		if _sel != "":
			_entry(_sel)["scale"] = v
			queue_redraw())
	row.add_child(_size_slider)
	var op := HSlider.new()
	op.min_value = 0.2
	op.max_value = 1.0
	op.step = 0.05
	op.value = float(Settings.get_value("ui_opacity", 0.75))
	op.custom_minimum_size = Vector2(140, 44)
	op.value_changed.connect(func(v: float) -> void:
		Settings.set_value("ui_opacity", v, false)
		queue_redraw())
	var opl := Label.new()
	opl.text = "Opacity"
	row.add_child(opl)
	row.add_child(op)
	var reset := Button.new()
	reset.text = "Reset"
	reset.pressed.connect(func() -> void:
		_layout = {}
		_sel = ""
		queue_redraw())
	row.add_child(reset)
	var done := Button.new()
	done.text = "Save"
	done.pressed.connect(_save)
	row.add_child(done)

func _entry(id: String) -> Dictionary:
	if not _layout.has(id):
		_layout[id] = {"pos": TouchControls.BUTTONS[id][2], "scale": 1.0}
	return _layout[id]

func _btn(id: String) -> Array:
	var vs := get_viewport_rect().size
	var d: Array = TouchControls.BUTTONS[id]
	var pos: Vector2 = d[2]
	var sc := float(Settings.get_value("ui_scale", 1.0))
	if _layout.has(id):
		pos = _layout[id].get("pos", pos)
		sc *= float(_layout[id].get("scale", 1.0))
	return [Vector2(pos.x * vs.x, pos.y * vs.y), float(d[3]) * vs.y * sc]

func _gui_input(e: InputEvent) -> void:
	var pos := Vector2.ZERO
	var down := false
	var up := false
	var moved := false
	if e is InputEventScreenTouch:
		pos = (e as InputEventScreenTouch).position
		down = e.pressed
		up = not e.pressed
	elif e is InputEventMouseButton and (e as InputEventMouseButton).button_index == MOUSE_BUTTON_LEFT:
		pos = (e as InputEventMouseButton).position
		down = e.pressed
		up = not e.pressed
	elif e is InputEventScreenDrag:
		pos = (e as InputEventScreenDrag).position
		moved = true
	elif e is InputEventMouseMotion:
		pos = (e as InputEventMouseMotion).position
		moved = true
	else:
		return
	if down:
		_sel = ""
		for id: String in TouchControls.BUTTONS:
			var b := _btn(id)
			if pos.distance_to(b[0]) < float(b[1]) * 1.1:
				_sel = id
		_drag = _sel != ""
		if _sel != "":
			_sel_label.text = String(TouchControls.BUTTONS[_sel][1]) if TouchControls.BUTTONS[_sel][1] != "" else _sel.capitalize()
			_size_slider.set_value_no_signal(float(_entry(_sel).get("scale", 1.0)))
		queue_redraw()
	elif up:
		_drag = false
	elif moved and _drag and _sel != "":
		var vs := get_viewport_rect().size
		_entry(_sel)["pos"] = Vector2(clampf(pos.x / vs.x, 0.03, 0.97), clampf(pos.y / vs.y, 0.05, 0.95))
		queue_redraw()
	accept_event()

func _draw() -> void:
	var vs := get_viewport_rect().size
	draw_rect(Rect2(Vector2.ZERO, vs), Color(0.05, 0.04, 0.03, 0.55))
	draw_rect(Rect2(Vector2.ZERO, Vector2(vs.x * TouchControls.JOY_ZONE, vs.y)), Color(1, 1, 1, 0.04))
	var font := UiTheme.ui_font()
	draw_string(font, Vector2(30, vs.y - 30), "Joystick zone (left) / camera drag (right)", HORIZONTAL_ALIGNMENT_LEFT, -1, 18, Color(1, 1, 1, 0.5))
	var op := float(Settings.get_value("ui_opacity", 0.75))
	for id: String in TouchControls.BUTTONS:
		var b := _btn(id)
		var c: Vector2 = b[0]
		var r: float = b[1]
		var sel := id == _sel
		draw_circle(c, r, Color(0.15, 0.1, 0.07, 0.55 * op))
		draw_arc(c, r, 0, TAU, 40, UiTheme.GOLD if sel else Color(1, 0.95, 0.85, op), 4.0 if sel else 2.0, true)
		var lbl: String = TouchControls.BUTTONS[id][1]
		if lbl == "":
			lbl = "USE"
		var fs := int(clampf(r * 0.42, 12, 26))
		var tw := font.get_string_size(lbl, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
		draw_string(font, c + Vector2(-tw * 0.5, fs * 0.35), lbl, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 0.97, 0.9, op))

func _save() -> void:
	Settings.set_value("button_layout", _layout)
	Settings.save_settings()
	Events.controls_layout_changed.emit()
	queue_free()

func _exit_tree() -> void:
	Game.ui_block(-1)
