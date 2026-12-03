class_name TouchControls
extends Control
## On-screen controls for phones: a floating analog stick on the left half of the
## screen (360 degrees, analog speed, push past the rim to sprint) and context
## buttons on the right whose labels follow the situation (attack / defence).
## Keyboard and gamepad work too. Implements the input-source interface used by
## HumanController: get_stick(), consume_events(), is_held(btn).
##
## Buttons: A pass / switch, B shoot / slide, Y through ball / tackle,
##          X lob-cross / press, R sprint.

signal pause_pressed

const LABELS := {
	"en": {"A": ["PASS", "SWITCH"], "B": ["SHOOT", "SLIDE"], "Y": ["THROUGH", "TACKLE"], "X": ["LOB", "PRESS"], "R": ["SPRINT", "SPRINT"]},
	"ar": {"A": ["تمرير", "تبديل"], "B": ["تسديد", "زحلقة"], "Y": ["بينية", "افتكاك"], "X": ["عالية", "ضغط"], "R": ["جري", "جري"]},
}
const KEYS := {KEY_J: "A", KEY_SPACE: "A", KEY_K: "B", KEY_L: "Y", KEY_I: "X", KEY_SHIFT: "R"}
const PADS := {JOY_BUTTON_A: "A", JOY_BUTTON_B: "B", JOY_BUTTON_X: "X", JOY_BUTTON_Y: "Y", JOY_BUTTON_RIGHT_SHOULDER: "R"}
const CHARGE_BTN := {"pass": "A", "through": "Y", "lob": "X", "shoot": "B"}

var human: HumanController
var lang := "ar"
var opacity := 0.9
var size_scale := 1.0
var haptics := true

var _stick_touch := -1
var _stick_base := Vector2.ZERO
var _stick_knob := Vector2.ZERO
var _stick_vec := Vector2.ZERO
var _stick_sprint := false
var _btn_touch := {}       # touch index -> button
var _held := {}            # button -> held by touch
var _key_held := {}        # button -> held by keyboard / pad
var _events: Array = []
var _layout := {}          # button -> [centre, radius]
var _pause_center := Vector2.ZERO
var _pause_r := 30.0
var _font: Font
var _font_ar: Font
var _pad_trigger := false


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_font = load("res://assets/fonts/Oswald.ttf")
	_font_ar = load("res://assets/fonts/Cairo.ttf")
	resized.connect(_relayout)
	_relayout()


func _relayout() -> void:
	var s := size
	var k := clampf(s.y / 720.0, 0.6, 2.0) * size_scale
	var br := s - Vector2(36.0, 30.0) * k
	_layout = {
		"B": [br + Vector2(-78.0, -92.0) * k, 74.0 * k],
		"A": [br + Vector2(-238.0, -58.0) * k, 60.0 * k],
		"Y": [br + Vector2(-226.0, -212.0) * k, 54.0 * k],
		"X": [br + Vector2(-78.0, -262.0) * k, 54.0 * k],
		"R": [br + Vector2(-392.0, -48.0) * k, 50.0 * k],
	}
	_pause_r = 28.0 * k
	_pause_center = Vector2(s.x - 48.0 * k, 46.0 * k)
	if _stick_touch < 0:
		_stick_base = _stick_rest()
		_stick_knob = _stick_base
	queue_redraw()


func _k() -> float:
	return clampf(size.y / 720.0, 0.6, 2.0) * size_scale


func _stick_rest() -> Vector2:
	var k := _k()
	return Vector2(190.0 * k, size.y - 170.0 * k)


func _stick_radius() -> float:
	return 92.0 * _k()


# =====================================================================
# input source interface
# =====================================================================

func get_stick() -> Vector2:
	if _stick_touch >= 0:
		return _stick_vec
	var v := Vector2.ZERO
	if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT):
		v.x -= 1.0
	if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT):
		v.x += 1.0
	if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP):
		v.y -= 1.0
	if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN):
		v.y += 1.0
	if v != Vector2.ZERO:
		return v.normalized()
	var pads := Input.get_connected_joypads()
	if pads.size() > 0:
		var j: int = pads[0]
		var a := Vector2(Input.get_joy_axis(j, JOY_AXIS_LEFT_X), Input.get_joy_axis(j, JOY_AXIS_LEFT_Y))
		var mag := minf(a.length(), 1.0)
		if mag > 0.18:
			return a.normalized() * ((mag - 0.18) / 0.82)
	return Vector2.ZERO


func consume_events() -> Array:
	var e := _events
	_events = []
	return e


func is_held(btn: String) -> bool:
	if btn == "R" and (_stick_sprint or _pad_trigger):
		return true
	return bool(_held.get(btn, false)) or bool(_key_held.get(btn, false))


# =====================================================================
# events
# =====================================================================

func _input(event: InputEvent) -> void:
	if not is_visible_in_tree():
		return
	if event is InputEventScreenTouch:
		var le: InputEventScreenTouch = make_input_local(event)
		if le.pressed:
			_touch_down(le.index, le.position)
		else:
			_touch_up(le.index)
	elif event is InputEventScreenDrag:
		var ld: InputEventScreenDrag = make_input_local(event)
		if ld.index == _stick_touch:
			_stick_move(ld.position)
	elif event is InputEventKey and not event.echo:
		if event.keycode in [KEY_ESCAPE, KEY_P] and event.pressed:
			pause_pressed.emit()
			return
		var b: String = KEYS.get(event.keycode, "")
		if b != "":
			_set_key(b, event.pressed)
	elif event is InputEventJoypadButton:
		if event.button_index == JOY_BUTTON_START and event.pressed:
			pause_pressed.emit()
			return
		var b2: String = PADS.get(event.button_index, "")
		if b2 != "":
			_set_key(b2, event.pressed)
	elif event is InputEventJoypadMotion and event.axis == JOY_AXIS_TRIGGER_RIGHT:
		_pad_trigger = event.axis_value > 0.45


func _set_key(b: String, pressed: bool) -> void:
	if bool(_key_held.get(b, false)) == pressed:
		return
	_key_held[b] = pressed
	_events.append([b, pressed])


func _touch_down(idx: int, pos: Vector2) -> void:
	if pos.distance_to(_pause_center) < _pause_r * 1.5:
		pause_pressed.emit()
		return
	# buttons first (generous hit area)
	var best := ""
	var bd := INF
	for b in _layout:
		var c: Vector2 = _layout[b][0]
		var r: float = _layout[b][1]
		var d := pos.distance_to(c)
		if d < r * 1.25 and d < bd:
			bd = d
			best = b
	if best != "":
		_btn_touch[idx] = best
		_held[best] = true
		_events.append([best, true])
		if haptics:
			Input.vibrate_handheld(12)
		queue_redraw()
		return
	# floating stick anywhere on the left part of the screen
	if pos.x < size.x * 0.48 and _stick_touch < 0:
		_stick_touch = idx
		var k := _k()
		_stick_base = Vector2(clampf(pos.x, 110.0 * k, size.x * 0.45), clampf(pos.y, 120.0 * k, size.y - 100.0 * k))
		_stick_move(pos)


func _touch_up(idx: int) -> void:
	if idx == _stick_touch:
		_stick_touch = -1
		_stick_vec = Vector2.ZERO
		_stick_sprint = false
		_stick_base = _stick_rest()
		_stick_knob = _stick_base
		queue_redraw()
		return
	if _btn_touch.has(idx):
		var b: String = _btn_touch[idx]
		_btn_touch.erase(idx)
		# still held by another finger?
		for other in _btn_touch:
			if _btn_touch[other] == b:
				return
		_held[b] = false
		_events.append([b, false])
		queue_redraw()


func _stick_move(pos: Vector2) -> void:
	var r := _stick_radius()
	var off := pos - _stick_base
	var d := off.length()
	_stick_sprint = d > r * 1.18
	# drag the base along when the thumb goes far past the rim
	if d > r * 1.6:
		_stick_base += off.normalized() * (d - r * 1.6)
		off = pos - _stick_base
		d = off.length()
	var v := off / r
	if v.length() > 1.0:
		v = v.normalized()
	# small dead zone with rescale so slow walking is still possible
	var mag := v.length()
	if mag < 0.1:
		v = Vector2.ZERO
	else:
		v = v / mag * ((mag - 0.1) / 0.9)
	_stick_vec = v
	_stick_knob = _stick_base + off.limit_length(r)
	queue_redraw()


func _process(_delta: float) -> void:
	queue_redraw()


# =====================================================================
# drawing
# =====================================================================

func _label(b: String) -> String:
	var attack := true
	if human != null:
		attack = human.attack_mode
	var tbl: Dictionary = LABELS.get(lang, LABELS["en"])
	return tbl[b][0 if attack else 1]


func _draw() -> void:
	var a := opacity
	var k := _k()
	# stick
	var r := _stick_radius()
	var active := _stick_touch >= 0
	draw_circle(_stick_base, r, Color(0, 0, 0, 0.18 * a))
	draw_arc(_stick_base, r, 0.0, TAU, 64, Color(1, 1, 1, (0.55 if active else 0.3) * a), 3.0 * k, true)
	if _stick_sprint:
		draw_arc(_stick_base, r * 1.18, 0.0, TAU, 64, Color(1.0, 0.8, 0.1, 0.7 * a), 3.0 * k, true)
	draw_circle(_stick_knob, 40.0 * k, Color(1, 1, 1, (0.55 if active else 0.32) * a))
	draw_arc(_stick_knob, 40.0 * k, 0.0, TAU, 48, Color(1, 1, 1, 0.8 * a), 2.0 * k, true)
	# buttons
	var font := _font_ar if lang == "ar" else _font
	for b in _layout:
		var c: Vector2 = _layout[b][0]
		var br: float = _layout[b][1]
		var pressed := is_held(b)
		var rr := br * (0.94 if pressed else 1.0)
		draw_circle(c, rr, Color(0.05, 0.07, 0.1, (0.55 if pressed else 0.38) * a))
		draw_arc(c, rr, 0.0, TAU, 64, Color(1, 1, 1, (0.95 if pressed else 0.6) * a), 3.0 * k, true)
		# charge ring for the action being powered up
		if human != null and human.charging != "" and CHARGE_BTN.get(human.charging, "") == b:
			var pw := human.power
			var col := Color(0.2, 1.0, 0.35).lerp(Color(1.0, 0.25, 0.1), clampf((pw - 0.55) / 0.45, 0.0, 1.0))
			draw_arc(c, rr + 7.0 * k, -PI * 0.5, -PI * 0.5 + TAU * pw, 64, Color(col, 0.95 * a), 7.0 * k, true)
		var txt := _label(b)
		var fs := int((20.0 if b == "B" else 17.0) * k)
		var tw := font.get_string_size(txt, HORIZONTAL_ALIGNMENT_CENTER, -1, fs).x
		draw_string(font, c + Vector2(-tw * 0.5, fs * 0.36), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 1, 0.95 * a))
	# pause
	draw_circle(_pause_center, _pause_r, Color(0, 0, 0, 0.35 * a))
	var bw := 5.0 * k
	var bh := 18.0 * k
	draw_rect(Rect2(_pause_center + Vector2(-bw * 1.5, -bh * 0.5), Vector2(bw, bh)), Color(1, 1, 1, 0.9 * a))
	draw_rect(Rect2(_pause_center + Vector2(bw * 0.5, -bh * 0.5), Vector2(bw, bh)), Color(1, 1, 1, 0.9 * a))


## clears every held state (used when pausing / at stoppages)
func reset() -> void:
	for b in _held:
		if _held[b]:
			_events.append([b, false])
	_held.clear()
	_btn_touch.clear()
	_stick_touch = -1
	_stick_vec = Vector2.ZERO
	_stick_sprint = false
	_stick_base = _stick_rest()
	_stick_knob = _stick_base
