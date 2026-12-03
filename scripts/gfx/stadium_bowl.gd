class_name StadiumBowl
extends Node3D
## The stadium around the pitch: a closed two-tier bowl (rounded rectangle) with
## stepped seating, a crowd of instanced spectators that reacts to the play, a
## band of hospitality boxes between the tiers, a cantilevered roof with
## floodlights along its edge, LED advertising boards and the surround.

const CROWD_SHADER := preload("res://assets/shaders/crowd.gdshader")
const LED_SHADER := preload("res://assets/shaders/led_board.gdshader")

# stand front (inner edge of the bowl): rounded rectangle around the pitch
const AX := Pitch.HALF_LENGTH + Pitch.RUNOFF_END + 3.0
const AZ := Pitch.HALF_WIDTH + Pitch.RUNOFF_SIDE + 3.0
const R0 := 10.0
const ROW_D := 0.85
const LOWER_ROWS := 22
const LOWER_RISE := 0.4
const LOWER_H0 := 1.2
const BOX_H := 3.0
const UPPER_ROWS := 18
const UPPER_RISE := 0.56
const SEAT_W := 0.58
const SPONSORS := ["KORA PRO", "SAHARA AIR", "NOVA MOBILE", "FALCON BANK", "ZAYTUN", "ORBIT SPORTS"]

var crowd_mat: ShaderMaterial
var crowd_mm: MultiMeshInstance3D
var _base: Array = []      # [point, outward normal] samples of the front path
var _excite := 0.0
var _excite_target := 0.0
var night := false


func build(quality: int, cfg: Dictionary, p_night: bool) -> void:
	night = p_night
	_sample_path()
	var lower_end := LOWER_ROWS * ROW_D
	var lower_top := LOWER_H0 + LOWER_ROWS * LOWER_RISE
	var upper_h0 := lower_top + BOX_H
	var upper_end := lower_end + UPPER_ROWS * ROW_D
	var upper_top := upper_h0 + UPPER_ROWS * UPPER_RISE
	var seat_mat := _seat_material()
	var concrete := _mat(Color(0.42, 0.43, 0.46), 0.95)
	var dark := _mat(Color(0.12, 0.13, 0.15), 0.8)
	# tiers
	_add(_tier_mesh(0.0, LOWER_H0, LOWER_ROWS, LOWER_RISE), seat_mat, "LowerTier")
	_add(_tier_mesh(lower_end, upper_h0, UPPER_ROWS, UPPER_RISE), seat_mat, "UpperTier")
	# walls: front of the lower tier, hospitality boxes, upper parapet, back wall
	_add(_wall_mesh(0.0, 0.0, LOWER_H0, 1.0), concrete, "FrontWall")
	_add(_wall_mesh(lower_end, lower_top, upper_h0, 1.0), _boxes_material(), "Boxes")
	_add(_wall_mesh(lower_end, upper_h0, upper_h0 + 0.9, 1.0), dark, "Parapet")
	_add(_wall_mesh(upper_end, upper_top, upper_top + 7.5, 1.0), dark, "BackWall")
	# roof
	var roof_in := 9.0
	var roof_h_in := upper_top + 6.0
	var roof_h_out := upper_top + 7.5
	_add(_ring_mesh(roof_in, upper_end + 1.0, roof_h_in, roof_h_out), _roof_material(), "Roof")
	_add(_wall_mesh(roof_in, roof_h_in - 1.2, roof_h_in, 1.0), dark, "RoofFascia")
	_floodlights(roof_in + 0.4, roof_h_in - 1.25)
	# ground between the boards and the stands
	_add(_ring_mesh(-3.2, 0.0, 0.012, 0.012), _mat(Color(0.2, 0.32, 0.18), 0.95), "Apron")
	_boards()
	_crowd(quality, cfg, lower_end, upper_h0)


# =====================================================================
# path helpers
# =====================================================================

## samples the stand-front path (straights + quarter circles) with outward normals
func _sample_path() -> void:
	_base.clear()
	var cx := AX - R0
	var cz := AZ - R0
	var corners := [[Vector2(cx, cz), 0.0], [Vector2(-cx, cz), PI * 0.5], [Vector2(-cx, -cz), PI], [Vector2(cx, -cz), PI * 1.5]]
	for ci in 4:
		var c: Vector2 = corners[ci][0]
		var a0: float = corners[ci][1]
		# straight leading into this corner
		var prev_c: Vector2 = corners[(ci + 3) % 4][0]
		var start := prev_c + Vector2(cos(a0), sin(a0)) * R0
		var end := c + Vector2(cos(a0), sin(a0)) * R0
		var n := Vector2(cos(a0), sin(a0))
		var seg := maxi(2, int(start.distance_to(end) / 4.0))
		for i in seg:
			var p := start.lerp(end, float(i) / float(seg))
			_base.append([Vector3(p.x, 0.0, p.y), Vector3(n.x, 0.0, n.y)])
		for k in 12:
			var a := a0 + PI * 0.5 * float(k) / 12.0
			var nn := Vector2(cos(a), sin(a))
			var pp := c + nn * R0
			_base.append([Vector3(pp.x, 0.0, pp.y), Vector3(nn.x, 0.0, nn.y)])


func _pt(i: int, off: float, h: float) -> Vector3:
	var b: Array = _base[i % _base.size()]
	var p: Vector3 = b[0] + b[1] * off
	p.y = h
	return p


func _add(mesh: Mesh, mat: Material, nm: String) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = nm
	mi.mesh = mesh
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	return mi


func _mat(c: Color, rough := 0.9) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.roughness = rough
	return m


# =====================================================================
# geometry
# =====================================================================

## stepped seating: treads (facing up) and risers (facing the pitch)
func _tier_mesh(off0: float, h0: float, rows: int, rise: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n := _base.size()
	for r in rows:
		var o0 := off0 + r * ROW_D
		var o1 := o0 + ROW_D
		var h := h0 + r * rise
		var u := 0.0
		for i in n:
			var a0 := _pt(i, o0, h)
			var a1 := _pt(i + 1, o0, h)
			var b0 := _pt(i, o1, h)
			var b1 := _pt(i + 1, o1, h)
			var du := a0.distance_to(a1) / SEAT_W
			# tread
			_quad(st, a0, a1, b1, b0, Vector3.UP, Vector2(u, 0.0), Vector2(u + du, 1.0))
			# riser up to the next row
			var c0 := Vector3(b0.x, h + rise, b0.z)
			var c1 := Vector3(b1.x, h + rise, b1.z)
			var nb: Vector3 = -(_base[i][1] as Vector3)
			_quad(st, b0, b1, c1, c0, nb, Vector2(u, 1.0), Vector2(u + du, 1.0))
			u += du
	st.generate_tangents()
	return st.commit()


func _quad(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3, nrm: Vector3, uv0: Vector2, uv1: Vector2) -> void:
	# winding so the face points along nrm
	var face := (b - a).cross(d - a)
	var flip := face.dot(nrm) > 0.0
	var verts := [a, b, c, a, c, d] if not flip else [a, c, b, a, d, c]
	var uvs := [uv0, Vector2(uv1.x, uv0.y), uv1, uv0, uv1, Vector2(uv0.x, uv1.y)] if not flip else [uv0, uv1, Vector2(uv1.x, uv0.y), uv0, Vector2(uv0.x, uv1.y), uv1]
	for k in 6:
		st.set_normal(nrm)
		st.set_uv(uvs[k])
		st.add_vertex(verts[k])


## vertical wall along the path at offset `off` from h0 to h1, facing the pitch
func _wall_mesh(off: float, h0: float, h1: float, tile: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var u := 0.0
	for i in _base.size():
		var a := _pt(i, off, h0)
		var b := _pt(i + 1, off, h0)
		var du := a.distance_to(b) / maxf(tile, 0.01)
		_quad(st, a, b, Vector3(b.x, h1, b.z), Vector3(a.x, h1, a.z), -(_base[i][1] as Vector3), Vector2(u, 1.0), Vector2(u + du, 0.0))
		u += du
	return st.commit()


## horizontal-ish ring between two offsets (roof, apron), visible from both sides
func _ring_mesh(off0: float, off1: float, h0: float, h1: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var u := 0.0
	for i in _base.size():
		var a0 := _pt(i, off0, h0)
		var a1 := _pt(i + 1, off0, h0)
		var b0 := _pt(i, off1, h1)
		var b1 := _pt(i + 1, off1, h1)
		var du := a0.distance_to(a1) / 4.0
		_quad(st, a0, a1, b1, b0, Vector3.UP, Vector2(u, 0.0), Vector2(u + du, 1.0))
		u += du
	return st.commit()


# =====================================================================
# materials
# =====================================================================

func _seat_material() -> StandardMaterial3D:
	var img := Image.create(64, 32, true, Image.FORMAT_RGBA8)
	img.fill(Color(0.36, 0.37, 0.4))
	var seat := Color(0.1, 0.22, 0.55)
	for y in range(4, 26):
		for x in range(6, 58):
			var edge := minf(minf(float(x - 6), float(57 - x)), minf(float(y - 4), float(25 - y)))
			img.set_pixel(x, y, seat.darkened(0.25) if edge < 2.0 else seat)
	img.generate_mipmaps()
	var m := StandardMaterial3D.new()
	m.albedo_texture = ImageTexture.create_from_image(img)
	m.roughness = 0.85
	m.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC
	return m


func _boxes_material() -> StandardMaterial3D:
	# glass fronted hospitality boxes with lit interiors
	var img := Image.create(64, 32, true, Image.FORMAT_RGBA8)
	img.fill(Color(0.08, 0.09, 0.11))
	for y in range(6, 24):
		for x in range(4, 60):
			if x % 16 < 2:
				continue
			var warm := Color(0.95, 0.85, 0.6) if (x / 16) % 3 != 1 else Color(0.7, 0.8, 0.95)
			img.set_pixel(x, y, Color(0.12, 0.14, 0.18).lerp(warm, 0.55 if y > 9 else 0.25))
	img.generate_mipmaps()
	var m := StandardMaterial3D.new()
	var tex := ImageTexture.create_from_image(img)
	m.albedo_texture = tex
	m.emission_enabled = true
	m.emission_texture = tex
	m.emission_energy_multiplier = 0.9 if night else 0.35
	m.roughness = 0.2
	m.metallic = 0.3
	m.uv1_scale = Vector3(0.12, 1.0, 1.0)
	return m


func _roof_material() -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(0.55, 0.57, 0.6)
	m.metallic = 0.6
	m.roughness = 0.45
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	return m


# =====================================================================
# floodlights, boards, crowd
# =====================================================================

func _floodlights(off: float, h: float) -> void:
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	var qm := QuadMesh.new()
	qm.size = Vector2(1.6, 0.9)
	mm.mesh = qm
	var xforms: Array = []
	for i in _base.size():
		if i % 2 == 1:
			continue
		var p := _pt(i, off, h)
		var nrm: Vector3 = _base[i][1]
		# face the pitch, tilted down
		var look := p - nrm * 10.0 + Vector3.DOWN * 7.0
		var t := Transform3D(Basis.IDENTITY, p).looking_at(look, Vector3.UP)
		t.basis = t.basis.rotated(t.basis.x.normalized(), 0.0)
		xforms.append(t.rotated_local(Vector3.UP, PI))
	mm.instance_count = xforms.size()
	for i in xforms.size():
		mm.set_instance_transform(i, xforms[i])
	var mi := MultiMeshInstance3D.new()
	mi.name = "Floodlights"
	mi.multimesh = mm
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = Color(1.0, 0.98, 0.92) * (3.2 if night else 0.9)
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	mi.material_override = m
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)


func _ad_atlas() -> Texture2D:
	# sponsor names rendered once into a texture (one row per sponsor)
	var vp := SubViewport.new()
	vp.size = Vector2i(1024, 64 * SPONSORS.size())
	vp.transparent_bg = true
	vp.render_target_update_mode = SubViewport.UPDATE_ONCE
	var font: Font = load("res://assets/fonts/Anton.ttf")
	for i in SPONSORS.size():
		var l := Label.new()
		l.text = SPONSORS[i]
		l.add_theme_font_override("font", font)
		l.add_theme_font_size_override("font_size", 44)
		l.add_theme_color_override("font_color", Color.WHITE)
		l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		l.position = Vector2(0, 64 * i)
		l.size = Vector2(1024, 64)
		vp.add_child(l)
	add_child(vp)
	return vp.get_texture()


func _boards() -> void:
	var bx := Pitch.HALF_LENGTH + Pitch.RUNOFF_END - 0.15
	var bz := Pitch.HALF_WIDTH + Pitch.RUNOFF_SIDE - 0.15
	var h := 0.95
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var u := 0.0
	# four straight runs; each faces the pitch
	var runs := [
		[Vector3(-bx + 4.0, 0, -bz), Vector3(bx - 4.0, 0, -bz), Vector3(0, 0, 1)],
		[Vector3(bx - 4.0, 0, bz), Vector3(-bx + 4.0, 0, bz), Vector3(0, 0, -1)],
		[Vector3(-bx, 0, bz - 3.0), Vector3(-bx, 0, -bz + 3.0), Vector3(1, 0, 0)],
		[Vector3(bx, 0, -bz + 3.0), Vector3(bx, 0, bz - 3.0), Vector3(-1, 0, 0)],
	]
	for r in runs:
		var a: Vector3 = r[0]
		var b: Vector3 = r[1]
		var nrm: Vector3 = r[2]
		var segs := int(a.distance_to(b) / 2.0)
		for i in segs:
			var p0 := a.lerp(b, float(i) / segs)
			var p1 := a.lerp(b, float(i + 1) / segs)
			var du := p0.distance_to(p1)
			_quad(st, p0, p1, p1 + Vector3(0, h, 0), p0 + Vector3(0, h, 0), nrm, Vector2(u, 1.0), Vector2(u + du, 0.0))
			u += du
		u = ceilf(u / 12.0) * 12.0
	var mi := MeshInstance3D.new()
	mi.name = "Boards"
	mi.mesh = st.commit()
	var m := ShaderMaterial.new()
	m.shader = LED_SHADER
	m.set_shader_parameter("atlas", _ad_atlas())
	m.set_shader_parameter("ad_count", SPONSORS.size())
	m.set_shader_parameter("brightness", 1.5 if night else 1.15)
	mi.material_override = m
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	# dark backs / frames
	var back := MeshInstance3D.new()
	var bm := BoxMesh.new()
	back.name = "BoardFrames"
	bm.size = Vector3(1, 1, 1)
	back.mesh = bm
	back.visible = false
	add_child(back)


func _crowd(quality: int, cfg: Dictionary, lower_end: float, upper_h0: float) -> void:
	var density: float = [0.45, 0.72, 0.92][clampi(quality, 0, 2)]
	var home_col := Color(0.8, 0.1, 0.1)
	var away_col := Color(0.1, 0.2, 0.8)
	if cfg.has("home"):
		home_col = TeamsDB.kit_color(TeamsDB.info(int(cfg["home"])), "home")
		away_col = TeamsDB.kit_color(TeamsDB.info(int(cfg.get("away", 1))), "home")
	var neutral := [Color(0.9, 0.9, 0.9), Color(0.15, 0.15, 0.18), Color(0.3, 0.35, 0.5), Color(0.55, 0.45, 0.35), Color(0.75, 0.75, 0.7)]
	var xforms: Array = []
	var customs: Array = []
	var rng := RandomNumberGenerator.new()
	rng.seed = 77
	var tiers := [[0.0, LOWER_H0, LOWER_ROWS, LOWER_RISE, false], [lower_end, upper_h0, UPPER_ROWS, UPPER_RISE, true]]
	for tier in tiers:
		var off0: float = tier[0]
		var h0: float = tier[1]
		var rows: int = tier[2]
		var rise: float = tier[3]
		var upper: bool = tier[4]
		for r in rows:
			var off := off0 + r * ROW_D + 0.32
			var h := h0 + r * rise
			# walk the row path at seat spacing
			var carry := 0.0
			for i in _base.size():
				var a := _pt(i, off, h)
				var b := _pt(i + 1, off, h)
				var seg := a.distance_to(b)
				var nrm: Vector3 = -(_base[i][1] as Vector3)
				var s := carry
				while s < seg:
					var p := a.lerp(b, s / seg)
					s += SEAT_W
					if rng.randf() > density:
						continue
					# no spectators in front of the TV gantry (main stand, upper tier)
					if upper and p.z > AZ and absf(p.x) < 47.0:
						continue
					var yaw := atan2(nrm.x, nrm.z) + rng.randf_range(-0.15, 0.15)
					var sc := rng.randf_range(0.9, 1.1)
					var t := Transform3D(Basis(Vector3.UP, yaw).scaled(Vector3(sc, sc, sc)), p + Vector3(0, 0.5 * sc, 0))
					xforms.append(t)
					# supporters wear their team's colour on "their" end
					var home_side := p.x < 0.0
					var col: Color
					var roll := rng.randf()
					if roll < 0.45:
						col = home_col if home_side else away_col
					elif roll < 0.55:
						col = away_col if home_side else home_col
					else:
						col = neutral[rng.randi() % neutral.size()]
					col = col.darkened(rng.randf_range(0.0, 0.25))
					customs.append(Color(col.r, col.g, col.b, rng.randf()))
				carry = s - seg
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.use_custom_data = true
	var qm := QuadMesh.new()
	qm.size = Vector2(0.56, 1.0)
	mm.mesh = qm
	mm.instance_count = xforms.size()
	for i in xforms.size():
		mm.set_instance_transform(i, xforms[i])
		mm.set_instance_custom_data(i, customs[i])
	crowd_mm = MultiMeshInstance3D.new()
	crowd_mm.name = "Crowd"
	crowd_mm.multimesh = mm
	crowd_mat = ShaderMaterial.new()
	crowd_mat.shader = CROWD_SHADER
	crowd_mm.material_override = crowd_mat
	crowd_mm.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(crowd_mm)


## 0 = calm .. 1 = on their feet (goal); eased over time
func set_excitement(v: float) -> void:
	_excite_target = clampf(v, 0.0, 1.0)


func _process(delta: float) -> void:
	if crowd_mat == null:
		return
	_excite = move_toward(_excite, _excite_target, delta * (1.5 if _excite_target > _excite else 0.4))
	crowd_mat.set_shader_parameter("excitement", _excite)
