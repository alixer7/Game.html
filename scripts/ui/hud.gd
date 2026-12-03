class_name MatchHUD
extends Control
## In-match HUD: score bug + clock, event banners, radar, the power bar and name
## of the controlled player, fades between restarts, and the pause / half-time /
## full-time panels (with match statistics).

signal resume_requested
signal restart_requested
signal quit_requested

var m: Match
var cam: Camera3D
var human: HumanController
var fade_rect: ColorRect
var banner_box: VBoxContainer
var banner_title: Label
var banner_sub: Label
var _banner_tween: Tween
var overlay: Control
var _fnum: Font
var _fui: Font
var _ftitle: Font
var _added_shown := 0


func setup(p_match: Match, p_cam: Camera3D) -> void:
	m = p_match
	cam = p_cam
	human = m.human
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_fnum = UIKit.font("num")
	_fui = UIKit.font()
	_ftitle = UIKit.font("title")
	# banner
	banner_box = VBoxContainer.new()
	banner_box.anchor_left = 0.5
	banner_box.anchor_right = 0.5
	banner_box.offset_left = -450
	banner_box.offset_right = 450
	banner_box.offset_top = 96
	banner_box.offset_bottom = 230
	banner_box.alignment = BoxContainer.ALIGNMENT_CENTER
	banner_box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(banner_box)
	banner_title = UIKit.outlined(UIKit.label("", 64, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "ar" if Game.is_ar() else "title"), 10)
	banner_sub = UIKit.outlined(UIKit.label("", 28, UIKit.TEXT), 6)
	banner_box.add_child(banner_title)
	banner_box.add_child(banner_sub)
	banner_box.modulate.a = 0.0
	# fade
	fade_rect = ColorRect.new()
	fade_rect.color = Color(0, 0, 0, 0)
	fade_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	fade_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(fade_rect)
	m.match_event.connect(_on_event)
	m.fade_requested.connect(fade)


func _process(_delta: float) -> void:
	queue_redraw()


# =====================================================================
# drawing: score bug, radar, power bar, player name
# =====================================================================

func _draw() -> void:
	if m == null:
		return
	var k := clampf(size.y / 720.0, 0.6, 2.0)
	_draw_score_bug(k)
	if m.phase not in [Match.Phase.HALF_TIME, Match.Phase.FULL_TIME] and overlay == null:
		_draw_radar(k)
		_draw_player_tag(k)
		_draw_hint(k)


func _draw_score_bug(k: float) -> void:
	var x := 22.0 * k
	var y := 16.0 * k
	var h := 44.0 * k
	var fs := int(25 * k)
	var t0: Team = m.teams[0]
	var t1: Team = m.teams[1]
	var wname := 74.0 * k
	var wscore := 78.0 * k
	var wclock := 86.0 * k
	var bar := 7.0 * k
	var total := bar * 2.0 + wname * 2.0 + wscore + wclock
	draw_rect(Rect2(x, y, total, h), Color(0.03, 0.05, 0.1, 0.88))
	draw_rect(Rect2(x, y, bar, h), t0.color)
	draw_string(_fnum, Vector2(x + bar, y + h * 0.72), t0.short_name, HORIZONTAL_ALIGNMENT_CENTER, wname, fs, UIKit.TEXT)
	var sx := x + bar + wname
	draw_rect(Rect2(sx, y, wscore, h), Color(0.95, 0.96, 1.0, 0.95))
	draw_string(_fnum, Vector2(sx, y + h * 0.74), "%d - %d" % [t0.score, t1.score], HORIZONTAL_ALIGNMENT_CENTER, wscore, int(27 * k), Color(0.05, 0.06, 0.1))
	var ax := sx + wscore
	draw_string(_fnum, Vector2(ax, y + h * 0.72), t1.short_name, HORIZONTAL_ALIGNMENT_CENTER, wname, fs, UIKit.TEXT)
	draw_rect(Rect2(ax + wname, y, bar, h), t1.color)
	var cx := ax + wname + bar
	draw_rect(Rect2(cx, y, wclock, h), Color(0.1, 0.13, 0.2, 0.92))
	draw_string(_fnum, Vector2(cx, y + h * 0.72), m.clock_text(), HORIZONTAL_ALIGNMENT_CENTER, wclock, fs, UIKit.ACCENT)
	if m.added_announced and m.added_time > 0.0:
		var bx := cx + wclock
		draw_rect(Rect2(bx, y, 46.0 * k, h), UIKit.ACCENT)
		draw_string(_fnum, Vector2(bx, y + h * 0.72), "+%d" % int(m.added_time / 60.0), HORIZONTAL_ALIGNMENT_CENTER, 46.0 * k, fs, Color(0.05, 0.05, 0.08))


func _draw_radar(k: float) -> void:
	var w := 232.0 * k
	var h := w * (68.0 / 105.0)
	var r := Rect2(size.x * 0.5 - w * 0.5, size.y - h - 14.0 * k, w, h)
	draw_rect(r, Color(0.05, 0.25, 0.1, 0.55))
	var line := Color(1, 1, 1, 0.45)
	draw_rect(r, line, false, 1.5)
	draw_line(Vector2(r.get_center().x, r.position.y), Vector2(r.get_center().x, r.end.y), line, 1.0)
	draw_arc(r.get_center(), 9.15 / 105.0 * w, 0.0, TAU, 24, line, 1.0)
	for sx in [-1.0, 1.0]:
		var bw := 16.5 / 105.0 * w
		var bh := 40.3 / 68.0 * h
		var bx: float = r.position.x if sx < 0.0 else r.end.x - bw
		draw_rect(Rect2(bx, r.get_center().y - bh * 0.5, bw, bh), line, false, 1.0)
	var cp = m.controlled_player()
	for p in m.players:
		var q: Vector3 = p.position
		var pt := _radar_pt(r, q)
		var col: Color = m.teams[p.team].color
		if p.keeper:
			col = col.lightened(0.3)
		draw_circle(pt, 3.6 * k, Color(0, 0, 0, 0.6))
		draw_circle(pt, 2.8 * k, col)
		if p == cp:
			draw_arc(pt, 6.0 * k, 0.0, TAU, 16, UIKit.ACCENT, 2.0 * k, true)
	draw_circle(_radar_pt(r, m.ball.position), 2.6 * k, Color.WHITE)


## "press PASS to take it" when the human has to restart play
func _draw_hint(k: float) -> void:
	if human == null or m.phase != Match.Phase.SET_PIECE or m.set_piece.taker != human.player:
		return
	if m.set_piece.taken or m.phase_time < 1.2:
		return
	var key := "hint_kickoff" if m.set_piece.kind == "kickoff" else "hint_restart"
	var txt := Game.t(key)
	var fs := int(24 * k)
	var tw := _fui.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	var pos := Vector2(size.x * 0.5 - tw * 0.5, size.y * 0.68)
	var a := 0.65 + 0.35 * sin(m.phase_time * 4.0)
	draw_rect(Rect2(pos + Vector2(-18, -fs * 1.05), Vector2(tw + 36, fs * 1.5)), Color(0, 0, 0, 0.55 * a))
	draw_string(_fui, pos, txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 1, a))


func _radar_pt(r: Rect2, q: Vector3) -> Vector2:
	var u := clampf((q.x + Pitch.HALF_LENGTH) / (Pitch.HALF_LENGTH * 2.0), -0.02, 1.02)
	var v := clampf((q.z + Pitch.HALF_WIDTH) / (Pitch.HALF_WIDTH * 2.0), -0.02, 1.02)
	return r.position + Vector2(u * r.size.x, v * r.size.y)


func _draw_player_tag(k: float) -> void:
	if human == null or cam == null:
		return
	var p: Footballer = human.player
	if p == null or not is_instance_valid(p):
		return
	var base := p.get_global_transform_interpolated().origin
	var head := base + Vector3(0, 2.95, 0)
	if cam.is_position_behind(head):
		return
	var sp := cam.unproject_position(head)
	var txt := "%d  %s" % [p.number, p.display_name]
	var fs := int(17 * k)
	var tw := _fui.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	draw_string_outline(_fui, sp + Vector2(-tw * 0.5, 0), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, int(5 * k), Color(0, 0, 0, 0.8))
	draw_string(_fui, sp + Vector2(-tw * 0.5, 0), txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(1, 1, 1, 0.95))
	# power bar under the feet while a kick is being charged
	if human.charging != "":
		var feet := cam.unproject_position(base + Vector3(0, -0.05, 0))
		var bw := 86.0 * k
		var bh := 11.0 * k
		var rr := Rect2(feet + Vector2(-bw * 0.5, 14.0 * k), Vector2(bw, bh))
		draw_rect(rr.grow(2.0 * k), Color(0, 0, 0, 0.75))
		var pw := human.power
		var col := Color(0.25, 1.0, 0.35).lerp(Color(1.0, 0.8, 0.1), clampf(pw / 0.6, 0.0, 1.0))
		if pw > 0.82:
			col = Color(1.0, 0.25, 0.12)
		draw_rect(Rect2(rr.position, Vector2(bw * pw, bh)), col)
		# where the gauge should stop for the team-mate being aimed at
		var ipw: float = human.aim.get("ideal_pw", -1.0)
		if ipw >= 0.0:
			var x := rr.position.x + bw * ipw
			draw_rect(Rect2(Vector2(x - 1.5 * k, rr.position.y - 4.0 * k), Vector2(3.0 * k, bh + 8.0 * k)), Color(1, 1, 1, 0.95))


# =====================================================================
# fades and banners
# =====================================================================

## fade to black over `duration`, hold while the restart is set up, fade back in
func fade(duration: float) -> void:
	var tw := create_tween()
	tw.tween_property(fade_rect, "color:a", 1.0, duration)
	tw.tween_interval(duration * 0.6)
	tw.tween_property(fade_rect, "color:a", 0.0, duration * 1.2)


func banner(title: String, sub := "", col := UIKit.ACCENT, hold := 2.2) -> void:
	banner_title.text = title
	banner_title.add_theme_color_override("font_color", col)
	banner_sub.text = sub
	banner_sub.visible = sub != ""
	if _banner_tween != null and _banner_tween.is_valid():
		_banner_tween.kill()
	banner_box.scale = Vector2(0.7, 0.7)
	banner_box.pivot_offset = Vector2(450, 50)
	_banner_tween = create_tween()
	_banner_tween.set_parallel(true)
	_banner_tween.tween_property(banner_box, "modulate:a", 1.0, 0.18)
	_banner_tween.tween_property(banner_box, "scale", Vector2.ONE, 0.25).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_banner_tween.chain().tween_interval(hold)
	_banner_tween.chain().tween_property(banner_box, "modulate:a", 0.0, 0.35)


func _team_label(ti: int) -> String:
	return m.teams[ti].name


func _on_event(kind: String, data: Dictionary) -> void:
	match kind:
		"goal":
			var sub: String = "%s %s" % [data.get("name", ""), data.get("minute", "")]
			if data.get("own_goal", false):
				sub = "%s (%s)" % [sub, Game.t("own_goal")]
			banner(Game.t("goal"), sub, UIKit.ACCENT, 3.2)
		"offside":
			banner(Game.t("offside"), data["player"].display_name, Color(1, 1, 1), 1.6)
		"card":
			var red: bool = data.get("card", "") == "red"
			banner(Game.t("red" if red else "yellow"), data["player"].display_name, Color(1.0, 0.2, 0.15) if red else Color(1.0, 0.85, 0.1), 2.0)
		"penalty":
			banner(Game.t("penalty"), _team_label(int(data["team"])), UIKit.ACCENT, 2.0)
		"free_kick", "corner":
			banner(Game.t(kind), _team_label(int(data["team"])), Color(1, 1, 1), 1.3)
		"woodwork":
			banner(Game.t("woodwork"), "", Color(1, 1, 1), 1.3)
		"added_time":
			banner("+%d" % int(data.get("minutes", 1)), Game.t("added_time"), UIKit.ACCENT, 1.6)
		"kickoff":
			if int(data.get("half", 1)) == 2 and m.clock < 1.0:
				banner(Game.t("second_half"), "", Color(1, 1, 1), 1.4)
		"half_time":
			show_break_panel(false)
		"full_time":
			show_break_panel(true)


# =====================================================================
# overlay panels
# =====================================================================

func _clear_overlay() -> void:
	if overlay != null:
		overlay.queue_free()
		overlay = null


func _overlay_root() -> Control:
	_clear_overlay()
	var root := Control.new()
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.mouse_filter = Control.MOUSE_FILTER_STOP
	root.process_mode = Node.PROCESS_MODE_ALWAYS
	var dim := ColorRect.new()
	dim.color = Color(0, 0, 0, 0.55)
	dim.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.add_child(dim)
	var center := CenterContainer.new()
	center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	center.name = "Center"
	root.add_child(center)
	add_child(root)
	overlay = root
	return center


func show_pause() -> void:
	var c := _overlay_root()
	var pn := UIKit.panel()
	c.add_child(pn)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 14)
	pn.add_child(v)
	v.add_child(UIKit.label(Game.t("paused"), 40, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "ar" if Game.is_ar() else "title"))
	v.add_child(UIKit.label("%s  %d - %d  %s   ·   %s" % [m.teams[0].short_name, m.teams[0].score, m.teams[1].score, m.teams[1].short_name, m.clock_text()], 24, UIKit.TEXT_DIM))
	var b1 := UIKit.button(Game.t("resume"), Vector2(360, 66), true)
	b1.pressed.connect(func(): resume_requested.emit())
	v.add_child(b1)
	var cam_row := UIKit.stepper(Game.t("camera"), Game.t("cam_%d" % int(Game.settings["camera"])), _change_camera, 560)
	v.add_child(cam_row)
	var b2 := UIKit.button(Game.t("restart"), Vector2(360, 62))
	b2.pressed.connect(func(): restart_requested.emit())
	v.add_child(b2)
	var b3 := UIKit.button(Game.t("quit_match"), Vector2(360, 62))
	b3.pressed.connect(func(): quit_requested.emit())
	v.add_child(b3)


func _change_camera(step: int) -> void:
	var cmode := wrapi(int(Game.settings["camera"]) + step, 0, 3)
	Game.settings["camera"] = cmode
	Game.save_settings()
	if cam is CameraRig:
		(cam as CameraRig).mode = cmode
		(cam as CameraRig).snap()
	show_pause()


func hide_overlay() -> void:
	_clear_overlay()


func show_break_panel(full_time: bool) -> void:
	var c := _overlay_root()
	var pn := UIKit.panel()
	c.add_child(pn)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 10)
	pn.add_child(v)
	v.add_child(UIKit.label(Game.t("full_time" if full_time else "half_time"), 40, UIKit.ACCENT, HORIZONTAL_ALIGNMENT_CENTER, "ar" if Game.is_ar() else "title"))
	var r := m.result()
	var score_row := HBoxContainer.new()
	score_row.add_theme_constant_override("separation", 18)
	score_row.alignment = BoxContainer.ALIGNMENT_CENTER
	var n0 := UIKit.label(m.teams[0].name, 28, UIKit.TEXT, HORIZONTAL_ALIGNMENT_RIGHT)
	n0.custom_minimum_size = Vector2(250, 0)
	var sc := UIKit.label("%d - %d" % [r["score"][0], r["score"][1]], 44, UIKit.TEXT, HORIZONTAL_ALIGNMENT_CENTER, "num")
	var n1 := UIKit.label(m.teams[1].name, 28, UIKit.TEXT, HORIZONTAL_ALIGNMENT_LEFT)
	n1.custom_minimum_size = Vector2(250, 0)
	score_row.add_child(n0)
	score_row.add_child(sc)
	score_row.add_child(n1)
	v.add_child(score_row)
	# scorers
	var sc_row := HBoxContainer.new()
	sc_row.alignment = BoxContainer.ALIGNMENT_CENTER
	sc_row.add_theme_constant_override("separation", 40)
	for ti in 2:
		var lines: Array = []
		for s in r["scorers"]:
			if int(s["team"]) == ti:
				lines.append("%s %s%s" % [s["name"], s["minute"], " (%s)" % Game.t("own_goal") if s["own_goal"] else ""])
		var l := UIKit.label("\n".join(lines), 18, UIKit.TEXT_DIM, HORIZONTAL_ALIGNMENT_RIGHT if ti == 0 else HORIZONTAL_ALIGNMENT_LEFT)
		l.custom_minimum_size = Vector2(300, 0)
		sc_row.add_child(l)
	v.add_child(sc_row)
	# stats
	var grid := GridContainer.new()
	grid.columns = 3
	grid.add_theme_constant_override("h_separation", 26)
	grid.add_theme_constant_override("v_separation", 2)
	var st: Array = r["stats"]
	var rows := [
		["possession", "%d%%" % roundi(r["possession"][0] * 100.0), "%d%%" % roundi(r["possession"][1] * 100.0)],
		["shots", str(st[0]["shots"]), str(st[1]["shots"])],
		["on_target", str(st[0]["on_target"]), str(st[1]["on_target"])],
		["passes", _pct(st[0]), _pct(st[1])],
		["tackles", str(st[0]["tackles"]), str(st[1]["tackles"])],
		["fouls", str(st[0]["fouls"]), str(st[1]["fouls"])],
		["corners", str(st[0]["corners"]), str(st[1]["corners"])],
		["offsides", str(st[0]["offsides"]), str(st[1]["offsides"])],
		["saves", str(st[0]["saves"]), str(st[1]["saves"])],
		["cards", "%d / %d" % [st[0]["yellow"], st[0]["red"]], "%d / %d" % [st[1]["yellow"], st[1]["red"]]],
	]
	for row in rows:
		var a := UIKit.label(row[1], 22, UIKit.TEXT, HORIZONTAL_ALIGNMENT_RIGHT, "num")
		a.custom_minimum_size = Vector2(120, 30)
		var mid := UIKit.label(Game.t(row[0]), 19, UIKit.TEXT_DIM)
		mid.custom_minimum_size = Vector2(260, 30)
		var b := UIKit.label(row[2], 22, UIKit.TEXT, HORIZONTAL_ALIGNMENT_LEFT, "num")
		b.custom_minimum_size = Vector2(120, 30)
		grid.add_child(a)
		grid.add_child(mid)
		grid.add_child(b)
	var gc := CenterContainer.new()
	gc.add_child(grid)
	v.add_child(gc)
	var btns := HBoxContainer.new()
	btns.alignment = BoxContainer.ALIGNMENT_CENTER
	btns.add_theme_constant_override("separation", 16)
	if full_time:
		var b1 := UIKit.button(Game.t("rematch"), Vector2(260, 62), true)
		b1.pressed.connect(func(): restart_requested.emit())
		btns.add_child(b1)
		var b2 := UIKit.button(Game.t("main_menu"), Vector2(260, 62))
		b2.pressed.connect(func(): quit_requested.emit())
		btns.add_child(b2)
	else:
		var b3 := UIKit.button(Game.t("continue"), Vector2(300, 62), true)
		b3.pressed.connect(func():
			hide_overlay()
			m.continue_after_break())
		btns.add_child(b3)
	v.add_child(btns)


func _pct(s: Dictionary) -> String:
	var n := int(s["passes"])
	if n == 0:
		return "-"
	return "%d%%" % roundi(100.0 * float(s["passes_ok"]) / float(n))
