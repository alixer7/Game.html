class_name TerrainBake
extends RefCounted
## Build-time terrain generator: evaluates the (expensive) height and colour
## functions on the 2 m grid and stores them as images in res://generated/world/.
## The game only samples those images (see Terrain), so phones never evaluate noise.
##   godot --headless --path . -s res://tools/bake_world.gd

const OUT_DIR := "res://generated/world/"
const D = preload("res://src/world/world_def.gd")

static var n_large: FastNoiseLite
static var n_mid: FastNoiseLite
static var n_ridge: FastNoiseLite
static var n_fine: FastNoiseLite
static var n_cell: FastNoiseLite
static var _road_segs: Array = []     # [a, b, half_width, outside]
static var n_mount: FastNoiseLite

static func _init_noise() -> void:
	if n_large:
		return
	n_large = FastNoiseLite.new()
	n_large.seed = 7
	n_large.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n_large.frequency = 0.0019
	n_large.fractal_type = FastNoiseLite.FRACTAL_FBM
	n_large.fractal_octaves = 4
	n_mid = FastNoiseLite.new()
	n_mid.seed = 11
	n_mid.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n_mid.frequency = 0.009
	n_mid.fractal_type = FastNoiseLite.FRACTAL_FBM
	n_mid.fractal_octaves = 3
	n_ridge = FastNoiseLite.new()
	n_ridge.seed = 23
	n_ridge.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n_ridge.frequency = 0.0026
	n_ridge.fractal_type = FastNoiseLite.FRACTAL_RIDGED
	n_ridge.fractal_octaves = 3
	n_mount = FastNoiseLite.new()
	n_mount.seed = 29
	n_mount.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n_mount.frequency = 0.0034
	n_mount.fractal_type = FastNoiseLite.FRACTAL_FBM
	n_mount.fractal_octaves = 4
	n_fine = FastNoiseLite.new()
	n_fine.seed = 31
	n_fine.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n_fine.frequency = 0.05
	n_cell = FastNoiseLite.new()
	n_cell.seed = 41
	n_cell.noise_type = FastNoiseLite.TYPE_CELLULAR
	n_cell.cellular_return_type = FastNoiseLite.RETURN_CELL_VALUE
	n_cell.cellular_jitter = 0.35
	n_cell.frequency = 0.012
	_site_h.clear()
	for site: String in D.SITE_FLAT:
		var c: Vector2 = D.SITES[site]
		_site_h[site] = natural_height(c.x, c.y)
	_road_segs.clear()
	for r in D.ROADS:
		var pts: Array = r.pts
		for i in pts.size() - 1:
			_road_segs.append([pts[i], pts[i + 1], float(r.w) * 0.5, r.get("out", false)])

static func smooth01(a: float, b: float, x: float) -> float:
	return smoothstep(a, b, x) if a < b else 1.0 - smoothstep(b, a, x)

# =============================================================================
# Height
# =============================================================================
static func shore_z(x: float) -> float:
	var nl := n_large.get_noise_2d(x * 1.7, 300.0)
	var s := 448.0 + nl * 30.0
	if absf(x) > 260.0:
		s += (absf(x) - 260.0) * 0.18
	return s

static func natural_height(x: float, z: float) -> float:
	var nl := n_large.get_noise_2d(x, z)
	var nm := n_mid.get_noise_2d(x, z)
	var h := 7.4 + nl * 4.0 + nm * 1.1
	# northern mountains
	var mm := smooth01(-420.0, -840.0, z)
	if mm > 0.0:
		# soft, rounded clay massifs with a few ridge lines (no needle peaks)
		var m1 := n_mount.get_noise_2d(x, z) * 0.5 + 0.5
		var r := n_ridge.get_noise_2d(x, z) * 0.5 + 0.5
		var k := clampf(m1 * 0.75 + r * 0.3 - 0.05, 0.0, 1.0)
		k = k * k * (3.0 - 2.0 * k)
		h += mm * (22.0 + k * 140.0) * (0.55 + 0.45 * mm)
	# western desert dunes
	var dm := smooth01(-360.0, -560.0, x) * (1.0 - mm)
	if dm > 0.0:
		var dune := sin((x * 0.82 + z * 0.42) / 15.0 + nm * 2.6)
		dune = pow(dune * 0.5 + 0.5, 2.2)
		h += dm * (2.0 + dune * (5.0 + 3.0 * n_fine.get_noise_2d(x * 0.2, z * 0.2)))
	# eastern farmland: gentle
	var fm := smooth01(380.0, 540.0, x) * (1.0 - mm)
	h = lerpf(h, 6.6 + nl * 1.8, fm * 0.75)
	# southern coast
	var sz := shore_z(x)
	var c := z - sz
	if c > -70.0:
		var land := h
		var beach := lerpf(3.2, -1.2, clampf((c + 70.0) / 80.0, 0.0, 1.0))
		var bed := lerpf(-1.2, -9.0, clampf((c - 10.0) / 140.0, 0.0, 1.0))
		var target := beach if c < 10.0 else bed
		h = lerpf(land, minf(land, target), smooth01(-70.0, -20.0, c))
		if c > -20.0:
			h = target + nm * 0.4
	return h

static func city_mask(x: float, z: float) -> float:
	var dx := maxf(maxf(D.CITY_MIN.x - x, x - D.CITY_MAX.x), 0.0)
	var dz := maxf(maxf(D.CITY_MIN.y - z, z - D.CITY_MAX.y), 0.0)
	var d := sqrt(dx * dx + dz * dz)
	return 1.0 - smoothstep(12.0, 70.0, d)

static func city_height(x: float, z: float) -> float:
	var h := D.CITY_Y + n_mid.get_noise_2d(x, z) * 0.12
	# citadel plateau (rounded rectangle) with the ramp of the main avenue
	var cx := clampf(x, -104.0, 96.0)
	var cz := clampf(z, -268.0, -158.0)
	var dcit := Vector2(x - cx, z - cz).length()
	var cit := 1.0 - smoothstep(0.0, 9.0, dcit)
	h = lerpf(h, D.CITADEL_Y, cit)
	if absf(x) < 9.0 and z > -160.0 and z < -110.0:
		var ramp := clampf((-110.0 - z) / 48.0, 0.0, 1.0)
		var edge := 1.0 - smoothstep(6.0, 9.0, absf(x))
		h = maxf(h, lerpf(h, D.CITY_Y + (D.CITADEL_Y - D.CITY_Y) * ramp, edge))
	# Rock of the Falls
	var fr: Dictionary = D.FALLS_ROCK
	var fc: Vector2 = fr.c
	var fd := Vector2(x, z).distance_to(fc) / float(fr.r)
	if fd < 1.0:
		var rock := smoothstep(1.0, 0.7, fd)
		var bumps := n_mid.get_noise_2d(x * 3.0, z * 3.0) * 1.2 * rock
		h = maxf(h, lerpf(D.CITY_Y, float(fr.top) + bumps, rock))
	return h

static func _road_flatten(x: float, z: float, h: float) -> float:
	var p := Vector2(x, z)
	for s in _road_segs:
		if not s[3]:
			continue
		var a: Vector2 = s[0]
		var b: Vector2 = s[1]
		var hw: float = s[2]
		var r := D.seg_dist(p, a, b)
		var d: float = r[0]
		if d > hw + 10.0:
			continue
		var q := a.lerp(b, r[1])
		var target := natural_height(q.x, q.y)
		var cm := city_mask(q.x, q.y)
		if cm > 0.0:
			target = lerpf(target, city_height(q.x, q.y), cm)
		var k := 1.0 - smoothstep(hw, hw + 10.0, d)
		h = lerpf(h, target, k)
	return h

static var _site_h := {}

static func _site_flatten(x: float, z: float, h: float) -> float:
	var p := Vector2(x, z)
	for site: String in D.SITE_FLAT:
		var c: Vector2 = D.SITES[site]
		var r: float = D.SITE_FLAT[site]
		var d := p.distance_to(c)
		if d > r * 1.7:
			continue
		var target: float
		if site == "oasis":
			target = D.OASIS_Y
		else:
			target = _site_h[site]
		h = lerpf(h, target, 1.0 - smoothstep(r, r * 1.7, d))
		if site == "oasis" and d < D.OASIS_POND_R + 5.0:
			h = minf(h, lerpf(D.OASIS_WATER - 1.5, h, smoothstep(D.OASIS_POND_R - 5.0, D.OASIS_POND_R + 5.0, d)))
	return h

static func height_raw(x: float, z: float) -> float:
	var h := natural_height(x, z)
	var cm := city_mask(x, z)
	if cm > 0.0:
		h = lerpf(h, city_height(x, z), cm)
	h = _site_flatten(x, z, h)
	h = _road_flatten(x, z, h)
	# harbour quay
	if absf(x) < 175.0 and z > 395.0 and z < 446.0:
		var k := (1.0 - smoothstep(150.0, 175.0, absf(x))) * (1.0 - smoothstep(438.0, 446.0, z)) * smoothstep(395.0, 410.0, z)
		h = lerpf(h, 2.4, k)
	# river / canal carving
	var ri := D.river_info(Vector2(x, z))
	var d: float = ri[0]
	var lvl: float = ri[1]
	var in_city := D.in_city(Vector2(x, z), -4.0)
	var w := D.RIVER_WIDTH * 0.5
	if in_city and int(ri[2]) > D.FALLS_LIP:
		# stone-walled canal: vertical banks (walls are meshes)
		if d < w:
			h = minf(h, lvl - 1.3)
	elif d < w + 30.0:
		var bed := lvl - 1.5 + (d / w) * (d / w) * 1.0
		if d < w:
			h = minf(h, bed)
		else:
			var bank := lvl + 0.5 + (d - w) * 0.35
			h = minf(h, lerpf(bank, h, smoothstep(w, w + 30.0, d)))
	# plunge pool below the waterfall
	var pool := Vector2(D.RIVER[D.FALLS_LIP + 1][0], D.RIVER[D.FALLS_LIP + 1][1])
	var dp := Vector2(x, z).distance_to(pool)
	if dp < 15.0:
		h = minf(h, lerpf(float(D.RIVER[D.FALLS_LIP + 1][2]) - 1.6, h, smoothstep(11.0, 15.0, dp)))
	return h

# =============================================================================
# Colour (RGB albedo) + ground class (A: 0 grass, 64 sand, 128 road/paved, 192 field, 255 rock)
# =============================================================================
static func color_raw(x: float, z: float, h: float, slope: float) -> Color:
	var nm := n_mid.get_noise_2d(x * 1.3, z * 1.3)
	var nf := n_fine.get_noise_2d(x, z)
	var grass := Color(0.6, 0.64, 0.36).lerp(Color(0.74, 0.7, 0.44), clampf(nm * 0.8 + 0.5, 0.0, 1.0))
	var sand := Color(0.92, 0.79, 0.57).lerp(Color(0.95, 0.85, 0.66), clampf(nf * 0.5 + 0.5, 0.0, 1.0))
	var rock := Color(0.7, 0.52, 0.4).lerp(Color(0.62, 0.46, 0.36), clampf(nm + 0.5, 0.0, 1.0))
	var dirt := Color(0.76, 0.63, 0.47)
	var city_ground := Color(0.84, 0.73, 0.58).lerp(Color(0.8, 0.69, 0.55), clampf(nf + 0.5, 0.0, 1.0))
	var c := grass
	var cls := 0.0
	# biome weights
	var desert := smooth01(-340.0, -520.0, x)
	var mount := smooth01(-420.0, -760.0, z)
	var farm := smooth01(380.0, 520.0, x) * (1.0 - mount)
	c = c.lerp(sand, desert)
	if desert > 0.5:
		cls = 64.0
	if farm > 0.3:
		var cell := n_cell.get_noise_2d(x, z) * 0.5 + 0.5
		var fields := [Color(0.55, 0.66, 0.3), Color(0.82, 0.74, 0.38), Color(0.62, 0.5, 0.34), Color(0.48, 0.6, 0.28), Color(0.75, 0.68, 0.32)]
		var fc: Color = fields[int(cell * 4.99)]
		# furrows
		var fur := 0.92 + 0.08 * sin((x * 0.6 + z * 0.15) * 2.0 + cell * 20.0)
		c = c.lerp(fc * fur, farm)
		if farm > 0.6:
			cls = 192.0
	# mountains: rock on slopes, sparse green in valleys
	var rk := clampf(mount * 0.55 + smoothstep(0.35, 0.75, slope), 0.0, 1.0)
	c = c.lerp(rock, rk)
	# high meadows and scrub on gentle mountain slopes
	if mount > 0.3 and slope < 0.3:
		c = c.lerp(Color(0.5, 0.58, 0.32), (1.0 - smoothstep(0.12, 0.3, slope)) * 0.55 * smoothstep(0.3, 0.7, mount))
	if rk > 0.6:
		cls = 255.0
	# beach / seabed
	var sz := shore_z(x)
	if z > sz - 60.0:
		var b := smoothstep(sz - 60.0, sz - 30.0, z)
		c = c.lerp(Color(0.93, 0.86, 0.69), b)
		if z > sz + 8.0:
			c = Color(0.6, 0.66, 0.56).lerp(Color(0.86, 0.82, 0.66), clampf((h + 6.0) / 6.0, 0.0, 1.0))
		cls = 64.0
	# river banks: lush
	var ri := D.river_info(Vector2(x, z))
	if float(ri[0]) < 34.0 and not D.in_city(Vector2(x, z)):
		c = c.lerp(Color(0.42, 0.6, 0.32), (1.0 - smoothstep(8.0, 34.0, float(ri[0]))) * (1.0 - desert * 0.5) * (1.0 - mount * 0.7))
	# oasis
	var oa: Vector2 = D.SITES.oasis
	var od := Vector2(x, z).distance_to(oa)
	if od < 90.0:
		c = c.lerp(Color(0.45, 0.62, 0.32), 1.0 - smoothstep(30.0, 90.0, od))
	# city ground
	var cm := city_mask(x, z)
	if cm > 0.0:
		c = c.lerp(city_ground, smoothstep(0.3, 0.9, cm))
		if cm > 0.6:
			cls = 128.0
	# rock of the falls
	var fr: Dictionary = D.FALLS_ROCK
	var fd := Vector2(x, z).distance_to(fr.c) / float(fr.r)
	if fd < 1.0:
		c = c.lerp(Color(0.66, 0.5, 0.4).lerp(Color(0.58, 0.44, 0.36), clampf(nf + 0.5, 0.0, 1.0)), smoothstep(1.0, 0.72, fd) * 0.95)
		if fd < 0.62:
			c = c.lerp(Color(0.42, 0.58, 0.3), 0.75)
		if fd < 1.0 and fd > 0.62:
			cls = 255.0
	# roads
	var p := Vector2(x, z)
	for s in _road_segs:
		var r := D.seg_dist(p, s[0], s[1])
		var hw: float = s[2]
		if float(r[0]) < hw + 1.5:
			var k := 1.0 - smoothstep(hw - 1.0, hw + 1.5, float(r[0]))
			var road_col := dirt if s[3] else Color(0.86, 0.79, 0.68)
			c = c.lerp(road_col * (0.96 + 0.06 * nf), k * (0.85 if s[3] else 0.6))
			if k > 0.5:
				cls = 128.0
	c = c * (0.97 + 0.05 * nf)
	c.a = cls / 255.0
	return c

# =============================================================================
static func bake() -> void:
	_init_noise()
	var t0 := Time.get_ticks_msec()
	var n := D.N
	var heights := PackedFloat32Array()
	heights.resize(n * n)
	# Packed arrays are copy-on-write: workers fill per-row arrays held in a shared Array
	var shared := []
	shared.resize(n)
	var task2 := func(row: int) -> void:
		var z := -D.HALF + row * D.RES
		var line := PackedFloat32Array()
		line.resize(n)
		for col in n:
			line[col] = height_raw(-D.HALF + col * D.RES, z)
		shared[row] = line
	var gid := WorkerThreadPool.add_group_task(task2, n, -1, true, "terrain heights")
	WorkerThreadPool.wait_for_group_task_completion(gid)
	for row in n:
		var line: PackedFloat32Array = shared[row]
		for col in n:
			heights[row * n + col] = line[col]
	print("[bake] heights %d ms" % (Time.get_ticks_msec() - t0))
	var t1 := Time.get_ticks_msec()
	var colors := PackedByteArray()
	colors.resize(n * n * 4)
	var cshared := []
	cshared.resize(n)
	var task3 := func(row: int) -> void:
		var z := -D.HALF + row * D.RES
		var line := PackedByteArray()
		line.resize(n * 4)
		for col in n:
			var x := -D.HALF + col * D.RES
			var hc := heights[row * n + col]
			var hx := heights[row * n + mini(col + 1, n - 1)] - heights[row * n + maxi(col - 1, 0)]
			var hz := heights[mini(row + 1, n - 1) * n + col] - heights[maxi(row - 1, 0) * n + col]
			var slope := clampf(Vector2(hx, hz).length() / (2.0 * D.RES), 0.0, 2.0)
			var c := color_raw(x, z, hc, slope)
			line[col * 4] = int(clampf(c.r, 0.0, 1.0) * 255.0)
			line[col * 4 + 1] = int(clampf(c.g, 0.0, 1.0) * 255.0)
			line[col * 4 + 2] = int(clampf(c.b, 0.0, 1.0) * 255.0)
			line[col * 4 + 3] = int(clampf(c.a, 0.0, 1.0) * 255.0)
		cshared[row] = line
	gid = WorkerThreadPool.add_group_task(task3, n, -1, true, "terrain colours")
	WorkerThreadPool.wait_for_group_task_completion(gid)
	for row in n:
		var line: PackedByteArray = cshared[row]
		for i in n * 4:
			colors[row * n * 4 + i] = line[i]
	print("[bake] colours %d ms" % (Time.get_ticks_msec() - t1))
	DirAccess.make_dir_recursive_absolute(OUT_DIR)
	var himg := Image.create_from_data(n, n, false, Image.FORMAT_RF, heights.to_byte_array())
	var cimg := Image.create_from_data(n, n, false, Image.FORMAT_RGBA8, colors)
	ResourceSaver.save(himg, OUT_DIR + "height.res", ResourceSaver.FLAG_COMPRESS)
	ResourceSaver.save(cimg, OUT_DIR + "color.res", ResourceSaver.FLAG_COMPRESS)
	# previews for humans
	var prev := Image.create(n, n, false, Image.FORMAT_RGB8)
	for row in n:
		for col in n:
			var hh := heights[row * n + col]
			var v := clampf((hh + 10.0) / 120.0, 0.0, 1.0)
			prev.set_pixel(col, row, Color(v, v, v) if hh > 0.0 else Color(0.1, 0.3, 0.5 + v))
	prev.save_png(OUT_DIR + "height_preview.png")
	cimg.save_png(OUT_DIR + "color_preview.png")
	print("[bake] total %d ms" % (Time.get_ticks_msec() - t0))
