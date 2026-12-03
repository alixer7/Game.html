class_name TouchControls
extends Control
## eFootball-style on-screen controls for phones: a floating analog stick on the
## left half of the screen (360 degrees, analog speed, push past the rim to dash)
## and frosted-glass multi-buttons on the right. Each button shows an icon and a
## label for what it does right now, and both change between attack and defence:
##
##   button  attack                         defence
##   A       PASS                           SWITCH (flick: to the team-mate that way)
##   B       SHOOT                          SLIDE / CLEAR (ball at his feet)
##   Y       THROUGH BALL                   PRESS (hold)
##   X       LOFTED / CROSS                 MATCH-UP (hold)
##   R       DASH                           DASH
##
## Tap or hold a button; flick the finger off it as you let go for a variant:
##   PASS     up / down: lofted pass (a cross from wide)   right: driven lofted pass
##   THROUGH  up / down: lofted through ball               left: driven lofted through ball
##   SHOOT    up: finesse shot                              down: chip
##   PRESS    up: team pressure                             down: goalkeeper charges out
## Keyboard: WASD / arrows move, J or Space pass, K shoot, L through, I lofted,
## Shift dash; hold E (up), Q (down) or F (sideways) while letting go to flick.
## Gamepad: A B X Y, RB / RT dash, LB flick up, LT flick down, LB + LT sideways.
##
## Implements the input-source interface HumanController reads: get_stick(),
## consume_events() ([btn, true] on press, [btn, false, swipe] on release, the
## swipe in flick units: 1 = a flick), is_held(btn) and get_swipe(btn).

signal pause_pressed

const KEYS := {KEY_J: "A", KEY_SPACE: "A", KEY_K: "B", KEY_L: "Y", KEY_I: "X", KEY_SHIFT: "R"}
const PADS := {JOY_BUTTON_A: "A", JOY_BUTTON_B: "B", JOY_BUTTON_X: "X", JOY_BUTTON_Y: "Y", JOY_BUTTON_RIGHT_SHOULDER: "R"}
const CHARGE_BTN := {"pass": "A", "through": "Y", "lob": "X", "shoot": "B"}
const DEFAULT_ACTIONS := {"A": "pass", "B": "shoot", "Y": "through", "X": "lob", "R": "dash"}
## a drag of this many button radii is a flick
const FLICK_DIST := 0.55
const GLASS_EXTENT := 1.3          # must match EXTENT in glass_button.gdshaderinc
const ACCENT_ATTACK := Color(1.0, 0.76, 0.22)
const ACCENT_DEFENCE := Color(0.3, 0.78, 1.0)
const DIRS := {"up": Vector2(0, -1), "down": Vector2(0, 1), "left": Vector2(-1, 0), "right": Vector2(1, 0)}

const NAMES := {
	"pass": ["PASS", "تمرير"],
	"through": ["THROUGH", "بينية"],
	"lob": ["LOFTED", "عالية"],
	"cross": ["CROSS", "عرضية"],
	"shoot": ["SHOOT", "تسديد"],
	"dash": ["DASH", "انطلاق"],
	"switch": ["SWITCH", "تبديل"],
	"slide": ["SLIDE", "زحلقة"],
	"clear": ["CLEAR", "تشتيت"],
	"pressure": ["PRESS", "ضغط"],
	"matchup": ["MATCH-UP", "مراقبة"],
	"lob_low": ["DRIVEN LOFT", "عالية سريعة"],
	"through_lob": ["LOFTED THRU", "بينية عالية"],
	"through_lob_low": ["DRIVEN THRU", "بينية سريعة"],
	"finesse": ["FINESSE", "مقوّسة"],
	"chip": ["CHIP", "لوب"],
	"team_press": ["TEAM PRESS", "ضغط جماعي"],
	"keeper_charge": ["KEEPER OUT", "خروج الحارس"],
	"throw": ["THROW", "رمية"],
	"punt": ["PUNT", "ركلة طويلة"],
}

var human: HumanController
var lang := "ar"
var opacity := 0.9
var size_scale := 1.0
var haptics := true
var blur := true                   # frosted glass over the blurred pitch (false: plain tinted glass)

var _stick_touch := -1
var _stick_base := Vector2.ZERO
var _stick_knob := Vector2.ZERO
var _stick_vec := Vector2.ZERO
var _stick_sprint := false
var _btn_touch := {}               # touch index -> button
var _touch_from := {}              # touch index -> where the finger went down
var _touch_at := {}                # touch index -> where it is now
var _held := {}                    # button -> held by a finger
var _key_held := {}                # button -> held on the keyboard / pad
var _events: Array = []
var _layout := {}                  # button -> [centre, radius]
var _pause_center := Vector2.ZERO
var _pause_r := 26.0
var _font: Font
var _font_ar: Font
var _pad_trigger := false
var _pad_lb := false
var _pad_lt := false
var _mode := 0.0                   # 0 attack .. 1 defence, animated
var _press := {}                   # button -> 0..1, animated
var _shown := {}                   # button -> {cur, prev, t}: cross-fade of icon and label
var _felt := {}                    # touch index -> flick direction felt (haptics)
var _pill: StyleBoxFlat
var _glass: _Layer
var _overlay: _Layer


## a full-screen drawing layer: the glass discs (with the glass shader) and, over
## them, the icons and labels (children draw over their parent)
class _Layer extends Control:
	var paint: Callable

	func _draw() -> void:
		if paint.is_valid():
			paint.call(self)


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_font = load("res://assets/fonts/Oswald.ttf")
	_font_ar = load("res://assets/fonts/Cairo.ttf")
	_glass = _make_layer(_paint_glass)
	var mat := ShaderMaterial.new()
	mat.shader = load("res://assets/shaders/glass_button.gdshader" if blur else "res://assets/shaders/glass_button_flat.gdshader")
	_glass.material = mat
	_overlay = _make_layer(_paint_overlay)
	resized.connect(_relayout)
	_relayout()


func _make_layer(fn: Callable) -> _Layer:
	var l := _Layer.new()
	l.paint = fn
	l.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(l)
	l.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	return l


func _relayout() -> void:
	var s := size
	var k := _k()
	var br := s - Vector2(30.0, 26.0) * k
	# the four big multi-buttons in an arc around the right thumb, dash further in
	_layout = {
		"B": [br + Vector2(-84.0, -104.0) * k, 70.0 * k],   # shoot / slide - clear
		"A": [br + Vector2(-248.0, -64.0) * k, 64.0 * k],   # pass / switch
		"Y": [br + Vector2(-240.0, -226.0) * k, 56.0 * k],  # through / press
		"X": [br + Vector2(-88.0, -282.0) * k, 52.0 * k],   # lofted - cross / match-up
		"R": [br + Vector2(-402.0, -50.0) * k, 48.0 * k],   # dash
	}
	_pause_r = 24.0 * k
	_pause_center = Vector2(s.x - 46.0 * k, 44.0 * k)
	if _stick_touch < 0:
		_stick_base = _stick_rest()
		_stick_knob = _stick_base
	_pill = StyleBoxFlat.new()
	_pill.bg_color = Color(0.05, 0.07, 0.1, 0.8)
	_pill.set_corner_radius_all(int(14.0 * k))
	_pill.set_border_width_all(maxi(1, int(1.5 * k)))
	_pill.anti_aliasing = true
	_redraw()


func _k() -> float:
	return clampf(size.y / 720.0, 0.6, 2.0) * size_scale


func _stick_rest() -> Vector2:
	var k := _k()
	return Vector2(190.0 * k, size.y - 170.0 * k)


func _stick_radius() -> float:
	return 88.0 * _k()


func _knob_radius() -> float:
	return 38.0 * _k()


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


## the flick being made on a held button right now (1 = far enough for a flick)
func get_swipe(btn: String) -> Vector2:
	for idx in _btn_touch:
		if _btn_touch[idx] == btn:
			return _touch_swipe(idx)
	if bool(_key_held.get(btn, false)):
		return _key_swipe(btn)
	return Vector2.ZERO


func _touch_swipe(idx: int) -> Vector2:
	var b: String = _btn_touch.get(idx, "")
	if b == "" or not _layout.has(b):
		return Vector2.ZERO
	var r: float = _layout[b][1]
	var from: Vector2 = _touch_from.get(idx, Vector2.ZERO)
	var at: Vector2 = _touch_at.get(idx, from)
	return (at - from) / (r * FLICK_DIST)


## keyboard / pad flick modifiers: E or LB up, Q or LT down, F or LB + LT sideways
## (towards the side that has a variant: right for PASS, left for THROUGH)
func _key_swipe(btn: String) -> Vector2:
	var side := Input.is_key_pressed(KEY_F) or (_pad_lb and _pad_lt)
	if side:
		return Vector2(-1.5 if btn == "Y" else 1.5, 0.0)
	if Input.is_key_pressed(KEY_E) or _pad_lb:
		return Vector2(0.0, -1.5)
	if Input.is_key_pressed(KEY_Q) or _pad_lt:
		return Vector2(0.0, 1.5)
	return Vector2.ZERO


static func flick_dir(sw: Vector2) -> String:
	if sw.length() < 1.0:
		return ""
	if absf(sw.y) >= absf(sw.x):
		return "up" if sw.y < 0.0 else "down"
	return "left" if sw.x < 0.0 else "right"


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
			_touch_up(le.index, le.position, le.canceled)
	elif event is InputEventScreenDrag:
		var ld: InputEventScreenDrag = make_input_local(event)
		if ld.index == _stick_touch:
			_stick_move(ld.position)
		elif _btn_touch.has(ld.index):
			_touch_drag(ld.index, ld.position)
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
		if event.button_index == JOY_BUTTON_LEFT_SHOULDER:
			_pad_lb = event.pressed
			return
		var b2: String = PADS.get(event.button_index, "")
		if b2 != "":
			_set_key(b2, event.pressed)
	elif event is InputEventJoypadMotion:
		if event.axis == JOY_AXIS_TRIGGER_RIGHT:
			_pad_trigger = event.axis_value > 0.45
		elif event.axis == JOY_AXIS_TRIGGER_LEFT:
			_pad_lt = event.axis_value > 0.45


func _set_key(b: String, pressed: bool) -> void:
	if bool(_key_held.get(b, false)) == pressed:
		return
	if pressed:
		_events.append([b, true])
	else:
		_events.append([b, false, _key_swipe(b)])
	_key_held[b] = pressed


func _touch_down(idx: int, pos: Vector2) -> void:
	if pos.distance_to(_pause_center) < _pause_r * 1.6:
		pause_pressed.emit()
		return
	# buttons first (generous hit area)
	var best := ""
	var bd := INF
	for b in _layout:
		var c: Vector2 = _layout[b][0]
		var r: float = _layout[b][1]
		var d := pos.distance_to(c)
		if d < r * 1.22 and d < bd:
			bd = d
			best = b
	if best != "":
		_btn_touch[idx] = best
		_touch_from[idx] = pos
		_touch_at[idx] = pos
		_felt[idx] = ""
		if not bool(_held.get(best, false)):
			_held[best] = true
			_events.append([best, true])
		if haptics:
			Input.vibrate_handheld(12)
		return
	# floating stick anywhere on the left part of the screen
	if pos.x < size.x * 0.48 and _stick_touch < 0:
		_stick_touch = idx
		var k := _k()
		_stick_base = Vector2(clampf(pos.x, 110.0 * k, size.x * 0.45), clampf(pos.y, 120.0 * k, size.y - 100.0 * k))
		_stick_move(pos)


func _touch_drag(idx: int, pos: Vector2) -> void:
	_touch_at[idx] = pos
	var d := flick_dir(_touch_swipe(idx))
	if d != _felt.get(idx, ""):
		_felt[idx] = d
		if d != "" and haptics:
			Input.vibrate_handheld(8)


func _touch_up(idx: int, pos: Vector2, canceled := false) -> void:
	if idx == _stick_touch:
		_stick_touch = -1
		_stick_vec = Vector2.ZERO
		_stick_sprint = false
		_stick_base = _stick_rest()
		_stick_knob = _stick_base
		return
	if not _btn_touch.has(idx):
		return
	var b: String = _btn_touch[idx]
	_touch_at[idx] = pos
	var sw := Vector2.ZERO if canceled else _touch_swipe(idx)
	_btn_touch.erase(idx)
	_touch_from.erase(idx)
	_touch_at.erase(idx)
	_felt.erase(idx)
	# still held by another finger?
	for other in _btn_touch:
		if _btn_touch[other] == b:
			return
	_held[b] = false
	_events.append([b, false, sw])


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


## clears every held state (used when pausing / at stoppages)
func reset() -> void:
	for b in _held:
		if _held[b]:
			_events.append([b, false, Vector2.ZERO])
	_held.clear()
	_btn_touch.clear()
	_touch_from.clear()
	_touch_at.clear()
	_felt.clear()
	_stick_touch = -1
	_stick_vec = Vector2.ZERO
	_stick_sprint = false
	_stick_base = _stick_rest()
	_stick_knob = _stick_base


# =====================================================================
# what the buttons show
# =====================================================================

func _base_action(b: String) -> String:
	if human == null:
		return DEFAULT_ACTIONS.get(b, "")
	return human.button_action(b)


## the action the button plays if let go now (its flick variant while dragged)
func live_action(b: String) -> String:
	if human == null or not is_held(b):
		return _base_action(b)
	return human.flick_action(b, get_swipe(b))


## the directions in which a flick of the button plays something else
func _flick_dirs(b: String, base: String) -> Array:
	var out: Array = []
	if human == null or b == "R":
		return out
	for d in DIRS:
		if human.flick_action(b, DIRS[d] * 1.5) != base:
			out.append(d)
	return out


func _name(action: String) -> String:
	var n: Array = NAMES.get(action, [action.to_upper(), action])
	return n[1] if lang == "ar" else n[0]


func _accent() -> Color:
	return ACCENT_ATTACK.lerp(ACCENT_DEFENCE, _mode)


func _process(delta: float) -> void:
	var attack := human == null or human.attack_mode
	_mode = move_toward(_mode, 0.0 if attack else 1.0, delta * 5.0)
	for b in _layout:
		_press[b] = move_toward(float(_press.get(b, 0.0)), 1.0 if is_held(b) else 0.0, delta * 12.0)
		var want := live_action(b)
		if not _shown.has(b):
			_shown[b] = {"cur": want, "prev": "", "t": 1.0}
			continue
		var sh: Dictionary = _shown[b]
		if sh["cur"] != want:
			if float(sh["t"]) > 0.5:
				sh["prev"] = sh["cur"]
			sh["cur"] = want
			sh["t"] = 0.0
		else:
			sh["t"] = minf(1.0, float(sh["t"]) + delta * 7.0)
	_redraw()


func _redraw() -> void:
	if _glass != null:
		_glass.queue_redraw()
		_overlay.queue_redraw()


# =====================================================================
# drawing: glass layer
# =====================================================================

func _paint_glass(ci: CanvasItem) -> void:
	var a := opacity
	var on := _stick_touch >= 0
	_disc(ci, _stick_base, _stick_radius(), 0.0, 0.0, a * (0.85 if on else 0.62))
	_disc(ci, _stick_knob, _knob_radius(), 0.55 if on else 0.0, 0.8 if _stick_sprint else 0.0, a * (1.0 if on else 0.8))
	for b in _layout:
		var pr: float = _press.get(b, 0.0)
		var r: float = _layout[b][1] * (1.0 - 0.05 * pr)
		_disc(ci, _layout[b][0], r, pr, _charge(b), a)
	_disc(ci, _pause_center, _pause_r, 0.0, 0.0, a * 0.85)


## one glass disc: the data for the shader rides in the vertex colour
func _disc(ci: CanvasItem, c: Vector2, r: float, pressed: float, glow: float, alpha: float) -> void:
	var e := r * GLASS_EXTENT
	var col := Color(pressed, _mode, glow, alpha)
	ci.draw_polygon(PackedVector2Array([c + Vector2(-e, -e), c + Vector2(e, -e), c + Vector2(e, e), c + Vector2(-e, e)]),
		PackedColorArray([col, col, col, col]),
		PackedVector2Array([Vector2(0, 0), Vector2(1, 0), Vector2(1, 1), Vector2(0, 1)]))


## how far the kick on this button has been powered up (0 = not charging)
func _charge(b: String) -> float:
	if human == null or human.charging == "" or CHARGE_BTN.get(human.charging, "") != b:
		return 0.0
	return maxf(human.power, 0.05)


# =====================================================================
# drawing: icons, labels, gauges, flick hints
# =====================================================================

func _paint_overlay(ci: CanvasItem) -> void:
	var a := opacity
	var k := _k()
	var acc := _accent()
	# stick: the direction lights up on the rim; a ring while dashing
	var sr := _stick_radius()
	var mag := _stick_vec.length()
	if mag > 0.05:
		var ang := _stick_vec.angle()
		ci.draw_arc(_stick_base, sr * 0.9, ang - 0.45, ang + 0.45, 24, Color(acc, a * minf(1.0, 0.3 + mag)), 3.5 * k, true)
	if _stick_sprint:
		ci.draw_arc(_stick_base, sr * 1.17, 0.0, TAU, 72, Color(acc, 0.8 * a), 3.0 * k, true)
	ci.draw_arc(_stick_knob, _knob_radius() * 0.5, 0.0, TAU, 32, Color(1, 1, 1, 0.28 * a), 1.5 * k, true)
	for b in _layout:
		_paint_button(ci, b, a, k, acc)
	# pause
	var bw := 4.0 * k
	var bh := 13.0 * k
	ci.draw_rect(Rect2(_pause_center + Vector2(-bw * 1.6, -bh * 0.5), Vector2(bw, bh)), Color(1, 1, 1, 0.9 * a))
	ci.draw_rect(Rect2(_pause_center + Vector2(bw * 0.6, -bh * 0.5), Vector2(bw, bh)), Color(1, 1, 1, 0.9 * a))


func _paint_button(ci: CanvasItem, b: String, a: float, k: float, acc: Color) -> void:
	var c: Vector2 = _layout[b][0]
	var pr: float = _press.get(b, 0.0)
	var r: float = _layout[b][1] * (1.0 - 0.05 * pr)
	var sh: Dictionary = _shown.get(b, {})
	if sh.is_empty():
		return
	# icon and label, cross-fading when the action changes
	var t := smoothstep(0.0, 1.0, float(sh["t"]))
	if sh["prev"] != "" and t < 1.0:
		_glyph(ci, sh["prev"], c, r, lerpf(1.0, 0.78, t), a * (1.0 - t))
	_glyph(ci, sh["cur"], c, r, lerpf(0.78, 1.0, t), a * t)
	# power gauge round the button, with the ideal weight of the pass aimed at
	var pw := _charge(b)
	if pw > 0.0:
		var col := Color(0.3, 1.0, 0.5).lerp(Color(1.0, 0.32, 0.16), clampf((pw - 0.55) / 0.45, 0.0, 1.0))
		ci.draw_arc(c, r * 1.12, -PI * 0.5, -PI * 0.5 + TAU * pw, 64, Color(col, 0.95 * a), 5.0 * k, true)
		var ip: float = float(human.aim.get("ideal_pw", -1.0))
		if ip >= 0.0:
			var ang := -PI * 0.5 + TAU * ip
			var dv := Vector2(cos(ang), sin(ang))
			ci.draw_line(c + dv * r * 1.02, c + dv * r * 1.24, Color(1, 1, 1, 0.95 * a), 3.0 * k, true)
	# flick hints while held
	if is_held(b) and b != "R":
		_paint_flicks(ci, b, c, r, a, k, acc)


## chevrons round a held button for the flicks it has; the one being made lights
## up and its name shows in a tag above the button (the thumb hides the label)
func _paint_flicks(ci: CanvasItem, b: String, c: Vector2, r: float, a: float, k: float, acc: Color) -> void:
	var base := _base_action(b)
	var sw := get_swipe(b)
	var cur := flick_dir(sw)
	if base == "switch":
		# switching by direction: an arrow the way the finger goes
		if cur != "":
			var dv := sw.normalized()
			var p0 := c + dv * r * 1.18
			var p1 := c + dv * r * 1.7
			ci.draw_line(p0, p1 - dv * 9.0 * k, Color(acc, 0.95 * a), 4.0 * k, true)
			_tri(ci, p1, dv, 13.0 * k, Color(acc, 0.95 * a))
		return
	var dirs := _flick_dirs(b, base)
	if dirs.is_empty():
		return
	for d in dirs:
		var dv: Vector2 = DIRS[d]
		var on: bool = d == cur
		var sz := (11.0 if on else 7.5) * k
		var col := Color(acc, 0.98 * a) if on else Color(1, 1, 1, 0.55 * a)
		_chevron(ci, c + dv * (r * 1.2 + sz), dv, sz, col, (3.2 if on else 2.4) * k)
	if cur in dirs:
		var txt := _name(live_action(b))
		var font := _font_ar if lang == "ar" else _font
		var fs := int(17.0 * k)
		var w := font.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
		var rect := _tag_rect(b, c, r, Vector2(w + 28.0 * k, fs * 1.55))
		_pill.border_color = Color(acc, 0.9)
		ci.draw_style_box(_pill, rect)
		var base_y := rect.position.y + rect.size.y * 0.5 + fs * (0.42 if lang == "ar" else 0.36)
		ci.draw_string(font, Vector2(rect.position.x + 14.0 * k, base_y), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 1, a))


## where the tag naming a flick goes: next to the button, clear of the other
## buttons (above it if there is room, else above-left, left or above-right)
func _tag_rect(b: String, c: Vector2, r: float, sz: Vector2) -> Rect2:
	var k := _k()
	var first := Rect2()
	for dv in [Vector2(0, -1), Vector2(-0.72, -0.7), Vector2(-1, 0), Vector2(0.72, -0.7)]:
		var d: Vector2 = dv
		# centre far enough out along d for the tag to clear this button's chevrons
		var reach := r * 1.32 + 10.0 * k + absf(d.x) * sz.x * 0.5 + absf(d.y) * sz.y * 0.5
		var rect := Rect2(c + d * reach - sz * 0.5, sz)
		rect.position.x = clampf(rect.position.x, 6.0 * k, size.x - sz.x - 6.0 * k)
		rect.position.y = clampf(rect.position.y, 6.0 * k, size.y - sz.y - 6.0 * k)
		if first.size == Vector2.ZERO:
			first = rect
		var clear := true
		for o in _layout:
			if o == b:
				continue
			var oc: Vector2 = _layout[o][0]
			var orad: float = _layout[o][1]
			var q := Vector2(clampf(oc.x, rect.position.x, rect.end.x), clampf(oc.y, rect.position.y, rect.end.y))
			if q.distance_to(oc) < orad * 1.05:
				clear = false
				break
		if clear:
			return rect
	return first


## icon above, label below, inside the disc
func _glyph(ci: CanvasItem, action: String, c: Vector2, r: float, scale: float, alpha: float) -> void:
	if alpha <= 0.01 or action == "":
		return
	var col := Color(1, 1, 1, 0.96 * alpha)
	var s := r * 0.29 * scale
	_icon(ci, action, c + Vector2(0.0, -r * 0.2), s, col)
	_label(ci, _name(action), c + Vector2(0.0, r * 0.5), r * (0.25 if lang == "ar" else 0.235) * scale, r * 1.5, col)


func _label(ci: CanvasItem, txt: String, pos: Vector2, px: float, max_w: float, col: Color) -> void:
	var font := _font_ar if lang == "ar" else _font
	var fs := maxi(8, int(px))
	var w := font.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	if w > max_w:
		fs = maxi(8, int(float(fs) * max_w / w))
		w = font.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	var p := pos + Vector2(-w * 0.5, 0.0)
	ci.draw_string(font, p + Vector2(0.0, maxf(1.0, fs * 0.08)), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(0, 0, 0, 0.5 * col.a))
	ci.draw_string(font, p, txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, col)


# ---------------------------------------------------------------- icons
# drawn in a unit box (-1..1, y down) around c, scaled by s pixels

func _icon(ci: CanvasItem, action: String, c: Vector2, s: float, col: Color) -> void:
	var w := maxf(1.6, s * 0.17)
	var dim := Color(col, col.a * 0.5)
	match action:
		"pass":
			_ball(ci, c, s, Vector2(-0.7, 0.0), 0.27, col)
			_arrow(ci, c, s, [Vector2(-0.34, 0.0), Vector2(1.0, 0.0)], col, w)
		"through":
			_poly(ci, c, s, [Vector2(0.14, -1.0), Vector2(0.14, -0.5)], dim, w * 1.7)
			_poly(ci, c, s, [Vector2(0.14, 0.5), Vector2(0.14, 1.0)], dim, w * 1.7)
			_ball(ci, c, s, Vector2(-0.8, 0.0), 0.22, col)
			_arrow(ci, c, s, [Vector2(-0.5, 0.0), Vector2(1.02, 0.0)], col, w)
		"lob", "lob_low", "throw", "punt":
			var hi := action != "lob_low"
			_poly(ci, c, s, [Vector2(-1.0, 0.82), Vector2(1.0, 0.82)], dim, w * 0.7)
			_ball(ci, c, s, Vector2(-0.8, 0.56), 0.2, col)
			_arrow(ci, c, s, _bez(Vector2(-0.56, 0.42), Vector2(0.05, -1.35 if hi else -0.5), Vector2(0.9, 0.62 if hi else 0.2)), col, w)
			if not hi:
				_poly(ci, c, s, [Vector2(-1.0, 0.12), Vector2(-0.72, 0.12)], dim, w * 0.8)
		"cross":
			_poly(ci, c, s, [Vector2(-0.95, -0.2), Vector2(-0.95, -0.85), Vector2(0.25, -0.85), Vector2(0.25, -0.2)], dim, w * 0.9)
			_ball(ci, c, s, Vector2(0.84, 0.8), 0.19, col)
			_arrow(ci, c, s, _bez(Vector2(0.66, 0.62), Vector2(0.75, -0.75), Vector2(-0.34, -0.42)), col, w)
		"shoot":
			_poly(ci, c, s, [Vector2(-0.92, -0.25), Vector2(-0.08, -0.25)], col, w)
			_poly(ci, c, s, [Vector2(-1.05, 0.0), Vector2(-0.05, 0.0)], col, w)
			_poly(ci, c, s, [Vector2(-0.72, 0.25), Vector2(-0.08, 0.25)], col, w)
			_ball(ci, c, s, Vector2(0.42, 0.0), 0.4, col)
		"finesse":
			_ball(ci, c, s, Vector2(-0.74, 0.62), 0.2, col)
			_arrow(ci, c, s, _bez(Vector2(-0.48, 0.5), Vector2(1.0, 0.45), Vector2(0.5, -0.9)), col, w)
		"chip":
			_poly(ci, c, s, [Vector2(-1.0, 0.82), Vector2(1.0, 0.82)], dim, w * 0.7)
			_poly(ci, c, s, [Vector2(0.12, 0.82), Vector2(0.12, 0.05)], dim, w * 1.5)
			_ball(ci, c, s, Vector2(0.12, -0.12), 0.13, dim)
			_ball(ci, c, s, Vector2(-0.84, 0.62), 0.18, col)
			_arrow(ci, c, s, _bez(Vector2(-0.62, 0.48), Vector2(0.05, -1.7), Vector2(0.86, 0.6)), col, w)
		"through_lob", "through_lob_low":
			var hi2 := action == "through_lob"
			_poly(ci, c, s, [Vector2(0.05, 0.95), Vector2(0.05, 0.3)], dim, w * 1.3)
			_ball(ci, c, s, Vector2(-0.82, 0.62), 0.19, col)
			_arrow(ci, c, s, _bez(Vector2(-0.6, 0.48), Vector2(0.0, -1.3 if hi2 else -0.45), Vector2(0.95, 0.55 if hi2 else 0.25)), col, w)
			if not hi2:
				_poly(ci, c, s, [Vector2(-1.0, 0.1), Vector2(-0.7, 0.1)], dim, w * 0.8)
		"dash":
			_poly(ci, c, s, [Vector2(-0.66, -0.66), Vector2(-0.06, 0.0), Vector2(-0.66, 0.66)], col, w * 1.3)
			_poly(ci, c, s, [Vector2(0.06, -0.66), Vector2(0.66, 0.0), Vector2(0.06, 0.66)], col, w * 1.3)
		"switch":
			_ball(ci, c, s, Vector2.ZERO, 0.2, col)
			_arrow(ci, c, s, _arc_pts(0.68, deg_to_rad(195.0), deg_to_rad(335.0)), col, w, 0.4)
			_arrow(ci, c, s, _arc_pts(0.68, deg_to_rad(15.0), deg_to_rad(155.0)), col, w, 0.4)
		"slide":
			_poly(ci, c, s, [Vector2(-1.0, 0.84), Vector2(1.0, 0.84)], dim, w * 0.7)
			_poly(ci, c, s, [Vector2(-0.95, -0.5), Vector2(-0.2, -0.5)], dim, w)
			_poly(ci, c, s, [Vector2(-0.75, -0.2), Vector2(0.0, -0.2)], dim, w)
			_poly(ci, c, s, [Vector2(-0.85, 0.1), Vector2(0.3, 0.6)], col, w * 2.1)
			_ball(ci, c, s, Vector2(0.68, 0.52), 0.25, col)
		"clear":
			_ball(ci, c, s, Vector2(-0.62, 0.62), 0.25, col)
			_arrow(ci, c, s, [Vector2(-0.36, 0.36), Vector2(0.95, -0.95)], col, w * 1.45, 0.56)
		"pressure":
			_ball(ci, c, s, Vector2(0.66, 0.0), 0.25, col)
			_arrow(ci, c, s, [Vector2(-0.95, -0.78), Vector2(0.26, -0.2)], col, w, 0.36)
			_arrow(ci, c, s, [Vector2(-1.02, 0.0), Vector2(0.3, 0.0)], col, w, 0.36)
			_arrow(ci, c, s, [Vector2(-0.95, 0.78), Vector2(0.26, 0.2)], col, w, 0.36)
		"team_press":
			_ball(ci, c, s, Vector2.ZERO, 0.22, col)
			for sx in [-1.0, 1.0]:
				for sy in [-1.0, 1.0]:
					_arrow(ci, c, s, [Vector2(sx * 0.98, sy * 0.9), Vector2(sx * 0.36, sy * 0.32)], col, w, 0.34)
		"matchup":
			_poly(ci, c, s, [Vector2(0.0, -0.98), Vector2(0.76, -0.66), Vector2(0.68, 0.2), Vector2(0.0, 0.98),
				Vector2(-0.68, 0.2), Vector2(-0.76, -0.66), Vector2(0.0, -0.98)], col, w)
			_poly(ci, c, s, [Vector2(0.0, -0.55), Vector2(0.0, 0.55)], dim, w)
		"keeper_charge":
			_poly(ci, c, s, [Vector2(-0.8, 1.0), Vector2(-0.8, 0.46), Vector2(0.8, 0.46), Vector2(0.8, 1.0)], dim, w)
			_arrow(ci, c, s, [Vector2(0.0, 0.7), Vector2(0.0, -1.0)], col, w * 1.3, 0.5)
		_:
			_ball(ci, c, s, Vector2.ZERO, 0.3, col)


func _poly(ci: CanvasItem, c: Vector2, s: float, pts: Array, col: Color, w: float) -> void:
	var out := PackedVector2Array()
	for p in pts:
		out.append(c + p * s)
	ci.draw_polyline(out, col, w, true)


func _ball(ci: CanvasItem, c: Vector2, s: float, at: Vector2, rad: float, col: Color) -> void:
	ci.draw_circle(c + at * s, rad * s, col, true, -1.0, true)


## a polyline ending in an arrowhead whose tip is the last point
func _arrow(ci: CanvasItem, c: Vector2, s: float, pts: Array, col: Color, w: float, head := 0.44) -> void:
	var tip: Vector2 = pts[pts.size() - 1]
	var d: Vector2 = (tip - pts[pts.size() - 2]).normalized()
	var line: Array = []
	for p in pts:
		if (p as Vector2).distance_to(tip) > head * 0.7:
			line.append(p)
	line.append(tip - d * head * 0.7)
	_poly(ci, c, s, line, col, w)
	_tri(ci, c + tip * s, d, head * s, col)


func _tri(ci: CanvasItem, tip: Vector2, d: Vector2, sz: float, col: Color) -> void:
	var n := Vector2(-d.y, d.x)
	ci.draw_colored_polygon(PackedVector2Array([tip, tip - d * sz + n * sz * 0.62, tip - d * sz - n * sz * 0.62]), col)


func _chevron(ci: CanvasItem, at: Vector2, d: Vector2, sz: float, col: Color, w: float) -> void:
	var n := Vector2(-d.y, d.x)
	ci.draw_polyline(PackedVector2Array([at - d * sz * 0.5 + n * sz, at + d * sz * 0.5, at - d * sz * 0.5 - n * sz]), col, w, true)


static func _bez(p0: Vector2, ctrl: Vector2, p1: Vector2, n := 16) -> Array:
	var out: Array = []
	for i in n + 1:
		var t := float(i) / float(n)
		out.append(p0.lerp(ctrl, t).lerp(ctrl.lerp(p1, t), t))
	return out


static func _arc_pts(rad: float, a0: float, a1: float, n := 14) -> Array:
	var out: Array = []
	for i in n + 1:
		var a := lerpf(a0, a1, float(i) / float(n))
		out.append(Vector2(cos(a), sin(a)) * rad)
	return out
