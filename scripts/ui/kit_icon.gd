class_name KitIcon
extends Control
## Draws a team's kit (shirt with sleeves, collar, stripes / shading, shorts and
## socks) as a flat icon for the team-select screen.

var kit: Dictionary = {}:
	set(v):
		kit = v
		queue_redraw()


func _c(key: String, fallback := Color.WHITE) -> Color:
	var v = kit.get(key, fallback)
	return v if v is Color else fallback


func _draw() -> void:
	var s := size
	var u := minf(s.x / 180.0, s.y / 170.0)
	var o := Vector2((s.x - 180.0 * u) * 0.5, (s.y - 170.0 * u) * 0.5)
	var shirt := _c("shirt_a")
	var shirt_b := _c("shirt_b", shirt.darkened(0.3))
	var sleeve := _c("sleeve_col", shirt)
	var trim := _c("trim_col", Color.WHITE)
	var shorts := _c("shorts_a", Color.WHITE)
	var socks := _c("socks_a", shorts)
	var outline := Color(0, 0, 0, 0.55)
	var P := func(pts: Array) -> PackedVector2Array:
		var out := PackedVector2Array()
		for p in pts:
			out.append(o + (p as Vector2) * u)
		return out
	# socks
	draw_colored_polygon(P.call([Vector2(58, 140), Vector2(78, 140), Vector2(78, 168), Vector2(58, 168)]), socks)
	draw_colored_polygon(P.call([Vector2(102, 140), Vector2(122, 140), Vector2(122, 168), Vector2(102, 168)]), socks)
	# shorts
	var sh: PackedVector2Array = P.call([Vector2(52, 104), Vector2(128, 104), Vector2(132, 146), Vector2(96, 146), Vector2(90, 128), Vector2(84, 146), Vector2(48, 146)])
	draw_colored_polygon(sh, shorts)
	draw_polyline(sh + PackedVector2Array([sh[0]]), outline, 2.0 * u, true)
	# sleeves
	var sl: PackedVector2Array = P.call([Vector2(50, 10), Vector2(18, 26), Vector2(6, 58), Vector2(30, 66), Vector2(46, 42)])
	var sr: PackedVector2Array = P.call([Vector2(130, 10), Vector2(162, 26), Vector2(174, 58), Vector2(150, 66), Vector2(134, 42)])
	draw_colored_polygon(sl, sleeve)
	draw_colored_polygon(sr, sleeve)
	draw_polyline(sl + PackedVector2Array([sl[0]]), outline, 2.0 * u, true)
	draw_polyline(sr + PackedVector2Array([sr[0]]), outline, 2.0 * u, true)
	# body
	var body: PackedVector2Array = P.call([Vector2(50, 10), Vector2(72, 4), Vector2(90, 14), Vector2(108, 4), Vector2(130, 10), Vector2(134, 42), Vector2(132, 108), Vector2(48, 108), Vector2(46, 42)])
	draw_colored_polygon(body, shirt)
	if float(kit.get("stripes", 0.0)) > 0.5:
		for i in 3:
			var x0 := 58.0 + i * 24.0
			draw_colored_polygon(P.call([Vector2(x0, 8), Vector2(x0 + 11, 8), Vector2(x0 + 11, 108), Vector2(x0, 108)]), shirt_b)
	else:
		# subtle side panels in the secondary colour
		draw_colored_polygon(P.call([Vector2(46, 42), Vector2(54, 40), Vector2(54, 108), Vector2(48, 108)]), shirt_b)
		draw_colored_polygon(P.call([Vector2(134, 42), Vector2(126, 40), Vector2(126, 108), Vector2(132, 108)]), shirt_b)
	draw_polyline(body + PackedVector2Array([body[0]]), outline, 2.0 * u, true)
	# collar
	draw_polyline(P.call([Vector2(72, 4), Vector2(90, 18), Vector2(108, 4)]), trim, 4.0 * u, true)
	# sleeve cuffs
	draw_line(o + Vector2(6, 58) * u, o + Vector2(30, 66) * u, trim, 4.0 * u, true)
	draw_line(o + Vector2(174, 58) * u, o + Vector2(150, 66) * u, trim, 4.0 * u, true)
