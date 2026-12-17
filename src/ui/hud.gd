class_name Hud
extends CanvasLayer
## In-game HUD: player health / stamina / posture, lock-on marker, enemy bars,
## notifications, interaction prompt and an optional FPS readout. Drawn in one
## canvas item for low overhead.

var root: Control
var font: Font
var _notes: Array = []            # [text, kind, time_left]
var _fps_smooth := 60.0
var show_fps := false
var _flash := 0.0
var _last_hp := -1.0
var _bubbles: Array = []          # [weakref(Node3D), text, time_left]

func bubble(who: Node3D, text: String, dur := 3.5) -> void:
	## Speech line above a character's head.
	for b in _bubbles:
		if b[0].get_ref() == who:
			b[1] = text
			b[2] = dur
			return
	_bubbles.append([weakref(who), text, dur])
	if _bubbles.size() > 5:
		_bubbles.pop_front()

func _ready() -> void:
	layer = 10
	root = Control.new()
	root.set_anchors_preset(Control.PRESET_FULL_RECT)
	root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.draw.connect(_draw_hud)
	add_child(root)
	font = UiTheme.ui_font()
	Events.notify.connect(_on_notify)
	show_fps = Settings.get_value("show_fps", false) or Game.arg("fps") != null
	Game.hud = self

func _on_notify(text: String, kind: String) -> void:
	_notes.append([text, kind, 3.5])
	if _notes.size() > 4:
		_notes.pop_front()

func _process(dt: float) -> void:
	_fps_smooth = lerpf(_fps_smooth, 1.0 / maxf(dt, 0.0001), 0.05)
	for n in _notes:
		n[2] -= dt
	_notes = _notes.filter(func(n: Array) -> bool: return n[2] > 0.0)
	for b in _bubbles:
		b[2] -= dt
	_bubbles = _bubbles.filter(func(b: Array) -> bool: return b[2] > 0.0 and b[0].get_ref() != null and (b[0].get_ref() as Node3D).visible)
	var p := Game.player as Fighter
	if p:
		if _last_hp >= 0.0 and p.hp < _last_hp:
			_flash = 0.45
		_last_hp = p.hp
	_flash = maxf(_flash - dt, 0.0)
	root.queue_redraw()

func _bar(pos: Vector2, size: Vector2, frac: float, col: Color, back := Color(0, 0, 0, 0.45)) -> void:
	root.draw_rect(Rect2(pos - Vector2(2, 2), size + Vector2(4, 4)), back)
	root.draw_rect(Rect2(pos, Vector2(size.x * clampf(frac, 0.0, 1.0), size.y)), col)

func _posture_bar(center: Vector2, half_w: float, h: float, frac: float) -> void:
	if frac <= 0.01:
		return
	var col := Color(1.0, 0.72, 0.25).lerp(Color(1.0, 0.25, 0.1), clampf((frac - 0.6) / 0.4, 0.0, 1.0))
	root.draw_rect(Rect2(center - Vector2(half_w + 2, h * 0.5 + 2), Vector2(half_w * 2 + 4, h + 4)), Color(0, 0, 0, 0.4))
	var w := half_w * clampf(frac, 0.0, 1.0)
	root.draw_rect(Rect2(center - Vector2(w, h * 0.5), Vector2(w * 2, h)), col)

func _draw_hud() -> void:
	var vs := root.get_viewport_rect().size
	var u := vs.y / 720.0
	var p := Game.player as Fighter
	if _flash > 0.0:
		root.draw_rect(Rect2(Vector2.ZERO, vs), Color(0.6, 0.05, 0.02, _flash * 0.35))
	if p:
		var x0 := 24.0 * u
		var y0 := 22.0 * u
		_bar(Vector2(x0, y0), Vector2(260 * u * p.max_hp / 160.0, 12 * u), p.hp / p.max_hp, Color(0.78, 0.2, 0.16))
		_bar(Vector2(x0, y0 + 20 * u), Vector2(200 * u * p.max_stamina / 110.0, 8 * u), p.stamina / p.max_stamina, Color(0.95, 0.8, 0.35))
		_posture_bar(Vector2(vs.x * 0.5, vs.y - 34 * u), 120 * u, 6 * u, p.posture / p.max_posture)
		if p.mount:
			# the animal's stamina (gallop) under the rider's own bars
			var m := p.mount
			var mf := m.stamina / float(m.HD.stamina)
			var mc := Color(0.55, 0.85, 0.6) if not m.winded else Color(0.85, 0.45, 0.3)
			_bar(Vector2(x0, y0 + 36 * u), Vector2(160 * u, 6 * u), mf, mc)
			root.draw_string(font, Vector2(x0 + 168 * u, y0 + 43 * u), m.display_name, HORIZONTAL_ALIGNMENT_LEFT, -1, int(13 * u), Color(1, 1, 0.9, 0.85))
		var cam := get_viewport().get_camera_3d()
		if cam:
			for f in Fighter.all:
				if f == p or f.team == p.team or not f.is_alive():
					continue
				var d := f.global_position.distance_to(p.global_position)
				if d > 14.0:
					continue
				var head := f.global_position + Vector3(0, f.height + 0.25, 0)
				if cam.is_position_behind(head):
					continue
				var sp := cam.unproject_position(head)
				var w := 70.0 * u
				if f.hp < f.max_hp or f == p.target:
					_bar(sp - Vector2(w * 0.5, 0), Vector2(w, 5 * u), f.hp / f.max_hp, Color(0.85, 0.25, 0.2))
				_posture_bar(sp + Vector2(0, 10 * u), w * 0.5, 4 * u, f.posture / f.max_posture)
				if f.state == Fighter.S.SURRENDER:
					var t := "Surrendered"
					var tw := font.get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, int(14 * u)).x
					root.draw_string(font, sp + Vector2(-tw * 0.5, -8 * u), t, HORIZONTAL_ALIGNMENT_LEFT, -1, int(14 * u), Color(1, 1, 0.85))
			var tgt := p.target
			if tgt and is_instance_valid(tgt) and p.get("lock_on") == true:
				var cp := tgt.global_position + Vector3(0, tgt.height * 0.62, 0)
				if not cam.is_position_behind(cp):
					var sp := cam.unproject_position(cp)
					var r := 13.0 * u
					root.draw_arc(sp, r, 0, TAU, 24, Color(1, 0.9, 0.6, 0.9), 2.0 * u, true)
					root.draw_circle(sp, 3.0 * u, Color(1, 0.85, 0.4, 0.95))
		if p.has_method("interact_prompt"):
			var ip: String = p.interact_prompt()
			if ip != "" and not (get_parent().has_node("TouchControls") and (get_parent().get_node("TouchControls") as CanvasLayer).visible):
				var t := "[E]  " + ip
				var fs := int(20 * u)
				var tw := font.get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
				root.draw_string(font, Vector2(vs.x * 0.5 - tw * 0.5, vs.y * 0.68), t, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 0.9))
	var cam3 := get_viewport().get_camera_3d()
	if cam3:
		for b in _bubbles:
			var who := b[0].get_ref() as Node3D
			var hp3 := who.global_position + Vector3(0, 2.15, 0)
			if cam3.is_position_behind(hp3) or hp3.distance_to(cam3.global_position) > 30.0:
				continue
			var sp := cam3.unproject_position(hp3)
			var fs := int(18 * u)
			var txt: String = b[1]
			var tw := font.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
			var a := clampf(float(b[2]) / 0.4, 0.0, 1.0)
			var r := Rect2(sp - Vector2(tw * 0.5 + 10 * u, fs * 1.15), Vector2(tw + 20 * u, fs * 1.5))
			root.draw_rect(r, Color(0.98, 0.95, 0.88, 0.88 * a))
			root.draw_colored_polygon(PackedVector2Array([sp + Vector2(-6 * u, fs * 0.35 - 1), sp + Vector2(6 * u, fs * 0.35 - 1), sp + Vector2(0, fs * 0.8)]), Color(0.98, 0.95, 0.88, 0.88 * a))
			root.draw_string(font, sp + Vector2(-tw * 0.5, 0), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(0.2, 0.13, 0.08, a))
	var ny := 70.0 * u
	for n in _notes:
		var fs := int(20 * u)
		var a := clampf(float(n[2]) / 0.6, 0.0, 1.0)
		var tw := font.get_string_size(n[0], HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
		root.draw_rect(Rect2(Vector2(vs.x * 0.5 - tw * 0.5 - 12 * u, ny - fs), Vector2(tw + 24 * u, fs * 1.45)), Color(0.1, 0.07, 0.05, 0.5 * a))
		root.draw_string(font, Vector2(vs.x * 0.5 - tw * 0.5, ny), n[0], HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 0.95, 0.8, a))
		ny += fs * 1.6
	if show_fps:
		root.draw_string(font, Vector2(vs.x - 150 * u, vs.y - 12 * u), "%d fps" % roundi(_fps_smooth), HORIZONTAL_ALIGNMENT_LEFT, -1, int(16 * u), Color(1, 1, 1, 0.8))
