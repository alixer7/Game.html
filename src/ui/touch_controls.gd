class_name TouchControls
extends CanvasLayer
## Mobile controls: floating joystick (push past the ring to sprint), camera drag
## on the right half, combat buttons arranged in a thumb arc around the attack
## button, context buttons. Buttons press the same InputMap actions as keyboard /
## gamepad, so gameplay code has a single input path.
## Layout is data: Settings.button_layout[id] = {"pos": Vector2 (0..1 of the
## screen), "scale": float} overrides the defaults below; opacity from Settings.

signal look_drag(rel: Vector2)

const JOY_ZONE := 0.42           # left fraction of the screen for the joystick
const SPRINT_PUSH := 1.32         # joystick push beyond the ring that triggers sprint

## id: [action, label, default anchor (fractions of the screen), radius (fraction of height), hold]
const BUTTONS := {
	"attack": ["attack_light", "ATTACK", Vector2(0.905, 0.75), 0.108, false],
	"heavy": ["attack_heavy", "HEAVY", Vector2(0.775, 0.865), 0.072, false],
	"block": ["block", "BLOCK", Vector2(0.765, 0.635), 0.074, true],
	"dodge": ["dodge", "DODGE", Vector2(0.84, 0.47), 0.066, false],
	"kick": ["kick", "KICK", Vector2(0.95, 0.47), 0.056, false],
	"lock": ["lock_on", "LOCK", Vector2(0.955, 0.3), 0.05, false],
	"interact": ["interact", "", Vector2(0.66, 0.47), 0.066, false],
	"mount": ["call_mount", "HORSE", Vector2(0.06, 0.42), 0.046, false],
	"pause": ["pause", "II", Vector2(0.965, 0.075), 0.04, false],
	"map": ["map", "MAP", Vector2(0.9, 0.075), 0.04, false],
}

var enabled := true
var pad: Control
var font: Font
var _touch_owner := {}            # touch index -> "joy" | "cam" | button id
var _pressed := {}                # button id -> true
var _joy_center := Vector2.ZERO
var _joy_vec := Vector2.ZERO
var _joy_raw := 0.0
var _sprinting := false
var interact_label := ""
var lock_active := false
var _layout := {}

func _ready() -> void:
	layer = 20
	pad = Control.new()
	pad.set_anchors_preset(Control.PRESET_FULL_RECT)
	pad.mouse_filter = Control.MOUSE_FILTER_IGNORE
	pad.draw.connect(_draw_pad)
	add_child(pad)
	font = ThemeDB.fallback_font
	enabled = DisplayServer.is_touchscreen_available() or Settings.get_value("force_touch_ui", false) or Game.arg("touch") != null
	visible = enabled
	Events.controls_layout_changed.connect(_reload_layout)
	Events.settings_changed.connect(_reload_layout)
	_reload_layout()

func _reload_layout() -> void:
	_layout = Settings.get_value("button_layout", {})
	pad.queue_redraw()

func button_rect(id: String) -> Array:
	## [center px, radius px]
	var vs := pad.get_viewport_rect().size
	var d: Array = BUTTONS[id]
	var pos: Vector2 = d[2]
	var sc := float(Settings.get_value("ui_scale", 1.0))
	if _layout.has(id):
		var o: Dictionary = _layout[id]
		pos = o.get("pos", pos)
		sc *= float(o.get("scale", 1.0))
	return [Vector2(pos.x * vs.x, pos.y * vs.y), float(d[3]) * vs.y * sc]

func _button_visible(id: String) -> bool:
	if id == "interact":
		return interact_label != ""
	return true

func _process(_dt: float) -> void:
	if not enabled:
		return
	var p := Game.player
	if p and p.has_method("interact_prompt"):
		var lbl: String = p.interact_prompt()
		if lbl != interact_label:
			interact_label = lbl
	lock_active = p != null and p.get("lock_on") == true
	pad.queue_redraw()

func _input(e: InputEvent) -> void:
	if not enabled or Game.ui_blocked():
		if Game.ui_blocked() and not _touch_owner.is_empty():
			for idx in _touch_owner.keys():
				_on_up(idx)
		return
	if e is InputEventScreenTouch:
		var t := e as InputEventScreenTouch
		if t.pressed:
			_on_down(t.index, t.position)
		else:
			_on_up(t.index)
		get_viewport().set_input_as_handled()
	elif e is InputEventScreenDrag:
		var d := e as InputEventScreenDrag
		var own: String = _touch_owner.get(d.index, "")
		if own == "joy":
			_update_joy(d.position)
		elif own == "cam":
			var s := 0.0042 * float(Settings.get_value("camera_sensitivity", 1.0))
			var rel := d.relative * s
			look_drag.emit(rel)
			if Game.camera_rig:
				Game.camera_rig.add_look_input(rel)
		get_viewport().set_input_as_handled()

func _on_down(idx: int, pos: Vector2) -> void:
	var vs := pad.get_viewport_rect().size
	for id in BUTTONS:
		if not _button_visible(id):
			continue
		var br := button_rect(id)
		if pos.distance_to(br[0]) <= float(br[1]) * 1.15:
			_touch_owner[idx] = id
			_pressed[id] = true
			Input.action_press(BUTTONS[id][0])
			if Settings.get_value("vibration", true):
				Input.vibrate_handheld(12)
			return
	if pos.x < vs.x * JOY_ZONE:
		_touch_owner[idx] = "joy"
		_joy_center = pos
		var r := vs.y * 0.11
		_joy_center.x = maxf(_joy_center.x, r * 1.2)
		_joy_center.y = minf(_joy_center.y, vs.y - r * 1.2)
		_update_joy(pos)
	else:
		_touch_owner[idx] = "cam"

func _on_up(idx: int) -> void:
	var own: String = _touch_owner.get(idx, "")
	_touch_owner.erase(idx)
	if own == "joy":
		_joy_vec = Vector2.ZERO
		_joy_raw = 0.0
		_apply_joy()
	elif own != "" and own != "cam":
		_pressed.erase(own)
		Input.action_release(BUTTONS[own][0])

func _update_joy(pos: Vector2) -> void:
	var r := pad.get_viewport_rect().size.y * 0.11
	var off := pos - _joy_center
	_joy_raw = off.length() / r
	if off.length() > r * 1.6:
		# drag the base along so direction changes stay responsive
		_joy_center = pos - off.normalized() * r * 1.6
		off = pos - _joy_center
	_joy_vec = off / r
	if _joy_vec.length() > 1.0:
		_joy_vec = _joy_vec.normalized()
	_apply_joy()

func _apply_joy() -> void:
	var v := _joy_vec
	var dz := 0.08
	var m := v.length()
	if m < dz:
		v = Vector2.ZERO
	_set_axis("move_right", "move_left", v.x)
	_set_axis("move_back", "move_forward", v.y)
	var spr := _joy_raw > SPRINT_PUSH
	if spr != _sprinting:
		_sprinting = spr
		if spr:
			Input.action_press("sprint")
		else:
			Input.action_release("sprint")

func _set_axis(pos_action: String, neg_action: String, v: float) -> void:
	if v > 0.0:
		Input.action_press(pos_action, v)
		Input.action_release(neg_action)
	elif v < 0.0:
		Input.action_press(neg_action, -v)
		Input.action_release(pos_action)
	else:
		Input.action_release(pos_action)
		Input.action_release(neg_action)

# -----------------------------------------------------------------------------
func _draw_pad() -> void:
	var vs := pad.get_viewport_rect().size
	var op := float(Settings.get_value("ui_opacity", 0.75))
	var white := Color(1, 0.98, 0.94, 0.55 * op)
	var dark := Color(0.12, 0.09, 0.07, 0.32 * op)
	# joystick
	var r := vs.y * 0.11
	var c := _joy_center if _touch_owner.values().has("joy") else Vector2(vs.y * 0.24, vs.y * 0.74)
	pad.draw_circle(c, r, dark)
	pad.draw_arc(c, r, 0, TAU, 48, Color(white, white.a * (1.6 if _sprinting else 1.0)), 3.0 if not _sprinting else 5.0, true)
	if _sprinting:
		pad.draw_arc(c, r * SPRINT_PUSH, 0, TAU, 48, Color(1.0, 0.85, 0.45, 0.6 * op), 2.0, true)
	pad.draw_circle(c + _joy_vec * r, r * 0.42, Color(1, 0.97, 0.92, 0.55 * op))
	# buttons
	for id in BUTTONS:
		if not _button_visible(id):
			continue
		var br := button_rect(id)
		var bc: Vector2 = br[0]
		var rad: float = br[1]
		var down := _pressed.has(id)
		var fill := Color(0.12, 0.09, 0.07, (0.5 if down else 0.3) * op)
		if id == "attack":
			fill = Color(0.55, 0.22, 0.12, (0.75 if down else 0.5) * op)
		elif id == "block":
			fill = Color(0.18, 0.38, 0.45, (0.75 if down else 0.45) * op)
		elif id == "lock" and lock_active:
			fill = Color(0.85, 0.6, 0.2, 0.6 * op)
		elif id == "interact":
			fill = Color(0.2, 0.45, 0.25, 0.65 * op)
		pad.draw_circle(bc, rad * (0.94 if down else 1.0), fill)
		pad.draw_arc(bc, rad, 0, TAU, 40, white, 2.0, true)
		var label: String = BUTTONS[id][1] if id != "interact" else interact_label.to_upper()
		var fs := int(clampf(rad * 0.36, 11.0, 28.0))
		var tw := font.get_string_size(label, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
		pad.draw_string(font, bc + Vector2(-tw * 0.5, fs * 0.35), label, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 1, 0.9 * op))
