class_name WaterBuilder
extends RefCounted
## Meshes for the sea, the river / city canal and the waterfall.

const D = preload("res://src/world/world_def.gd")

static func _arrays(P: PackedVector3Array, N: PackedVector3Array, C: PackedColorArray, UV: PackedVector2Array, I: PackedInt32Array) -> Array:
	var arr := []
	arr.resize(Mesh.ARRAY_MAX)
	arr[Mesh.ARRAY_VERTEX] = P
	arr[Mesh.ARRAY_NORMAL] = N
	arr[Mesh.ARRAY_COLOR] = C
	arr[Mesh.ARRAY_TEX_UV] = UV
	arr[Mesh.ARRAY_INDEX] = I
	return arr

static func sea_mesh() -> ArrayMesh:
	## Grid over the coastal waters (16 m cells, depth-tinted) + a coarse ring to the horizon.
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var C := PackedColorArray()
	var UV := PackedVector2Array()
	var I := PackedInt32Array()
	var cell := 16.0
	var x0 := -D.HALF - 64.0
	var z0 := 300.0
	var nx := int((D.HALF * 2.0 + 128.0) / cell) + 1
	var nz := int((D.HALF + 64.0 - z0) / cell) + 1
	for j in nz:
		for i in nx:
			var x := x0 + i * cell
			var z := z0 + j * cell
			var h := Terrain.height(x, z) if absf(x) <= D.HALF and z <= D.HALF else -12.0
			var depth := clampf(-h / 8.0, 0.0, 1.0)
			P.append(Vector3(x, D.SEA, z))
			N.append(Vector3.UP)
			C.append(Color(1, 1, 1, depth))
			UV.append(Vector2.ZERO)
	for j in nz - 1:
		for i in nx - 1:
			var a := j * nx + i
			# skip quads fully on land (all corners well above sea level)
			var land := true
			for q in [a, a + 1, a + nx, a + nx + 1]:
				var v: Vector3 = P[q]
				if absf(v.x) > D.HALF or v.z > D.HALF or Terrain.height(v.x, v.z) < 1.0:
					land = false
			if land:
				continue
			I.append_array([a, a + 1, a + nx, a + 1, a + nx + 1, a + nx])
	# horizon ring: big quads beyond the grid (south, and the open sea around the map)
	var far := 9000.0
	var base := P.size()
	var ring := [Vector3(x0, 0, z0), Vector3(x0 + (nx - 1) * cell, 0, z0), Vector3(x0 + (nx - 1) * cell, 0, z0 + (nz - 1) * cell), Vector3(x0, 0, z0 + (nz - 1) * cell),
		Vector3(-far, 0, z0), Vector3(far, 0, z0), Vector3(far, 0, far), Vector3(-far, 0, far)]
	for v: Vector3 in ring:
		P.append(v)
		N.append(Vector3.UP)
		C.append(Color(1, 1, 1, 1))
		UV.append(Vector2.ZERO)
	# inner rect edges -> outer rect (east, south, west strips)
	var quads := [[1, 5, 6, 2], [2, 6, 7, 3], [3, 7, 4, 0]]
	for q in quads:
		var a: int = base + q[0]
		var b: int = base + q[1]
		var c: int = base + q[2]
		var d: int = base + q[3]
		I.append_array([a, b, d, b, c, d])
	_fix_winding(P, I)
	var m := ArrayMesh.new()
	m.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, _arrays(P, N, C, UV, I))
	m.surface_set_material(0, Assets.mat_sea)
	m.custom_aabb = AABB(Vector3(-far, -2, z0 - 10.0), Vector3(far * 2.0, 4, far))
	return m

static func _fix_winding(P: PackedVector3Array, I: PackedInt32Array) -> void:
	## Make every triangle face up (Godot front faces are clockwise seen from the front).
	for t in range(0, I.size(), 3):
		var a := P[I[t]]
		var b := P[I[t + 1]]
		var c := P[I[t + 2]]
		if (b - a).cross(c - a).y > 0.0:
			var tmp := I[t + 1]
			I[t + 1] = I[t + 2]
			I[t + 2] = tmp

static func river_mesh() -> ArrayMesh:
	## Ribbon along the river polyline (excluding the waterfall drop).
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var C := PackedColorArray()
	var UV := PackedVector2Array()
	var I := PackedInt32Array()
	var parts := [[0, D.FALLS_LIP], [D.FALLS_LIP + 1, D.RIVER.size() - 1]]
	for part in parts:
		var samples := []   # [pos2, level, dir2]
		for i in range(int(part[0]), int(part[1])):
			var a := Vector2(D.RIVER[i][0], D.RIVER[i][1])
			var b := Vector2(D.RIVER[i + 1][0], D.RIVER[i + 1][1])
			var la: float = D.RIVER[i][2]
			var lb: float = D.RIVER[i + 1][2]
			var n := maxi(2, int(a.distance_to(b) / 4.0))
			for k in n:
				var t := float(k) / n
				samples.append([a.lerp(b, t), lerpf(la, lb, t), (b - a).normalized(), (la - lb) / maxf(a.distance_to(b), 1.0)])
		var last := int(part[1])
		var pe := Vector2(D.RIVER[last][0], D.RIVER[last][1])
		var pp := Vector2(D.RIVER[last - 1][0], D.RIVER[last - 1][1])
		samples.append([pe, float(D.RIVER[last][2]), (pe - pp).normalized(), 0.0])
		var cols := 5
		var start := P.size()
		for s in samples:
			var c: Vector2 = s[0]
			var lvl: float = s[1]
			var dir: Vector2 = s[2]
			var slope: float = s[3]
			var nrm := Vector2(-dir.y, dir.x)
			var in_city := D.in_city(c, -6.0)
			var hw := D.RIVER_WIDTH * 0.5 + (0.6 if in_city else 7.0)
			var speed := clampf(0.6 + slope * 30.0, 0.5, 3.0)
			for k in cols:
				var u := float(k) / (cols - 1) * 2.0 - 1.0
				var p := c + nrm * u * hw
				P.append(Vector3(p.x, lvl, p.y))
				N.append(Vector3.UP)
				var depth := 1.0 - absf(u)
				if in_city:
					depth = 0.35 + 0.65 * (1.0 - absf(u) * absf(u))
				C.append(Color(0.85, 0.95, 0.9, depth))
				UV.append(dir * speed)
		for j in samples.size() - 1:
			for k in cols - 1:
				var a := start + j * cols + k
				I.append_array([a, a + 1, a + cols, a + 1, a + cols + 1, a + cols])
	# plunge pool under the waterfall
	var pool := Vector2(D.RIVER[D.FALLS_LIP + 1][0], D.RIVER[D.FALLS_LIP + 1][1])
	var pc := P.size()
	var lvl := float(D.RIVER[D.FALLS_LIP + 1][2])
	P.append(Vector3(pool.x, lvl, pool.y))
	N.append(Vector3.UP)
	C.append(Color(0.85, 0.95, 0.9, 1.0))
	UV.append(Vector2(0, 0.4))
	var segs := 20
	for k in segs:
		var a := TAU * k / segs
		P.append(Vector3(pool.x + cos(a) * 12.0, lvl, pool.y + sin(a) * 12.0))
		N.append(Vector3.UP)
		C.append(Color(0.85, 0.95, 0.9, 0.2))
		UV.append(Vector2(cos(a), sin(a)) * 0.5)
	for k in segs:
		I.append_array([pc, pc + 1 + k, pc + 1 + (k + 1) % segs])
	_fix_winding(P, I)
	var m := ArrayMesh.new()
	m.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, _arrays(P, N, C, UV, I))
	m.surface_set_material(0, Assets.mat_water_flow)
	return m

static func waterfall_mesh() -> ArrayMesh:
	## Sheet hugging the rock face from the lip down into the plunge pool.
	var a := Vector2(D.RIVER[D.FALLS_LIP][0], D.RIVER[D.FALLS_LIP][1])
	var b := Vector2(D.RIVER[D.FALLS_LIP + 1][0], D.RIVER[D.FALLS_LIP + 1][1])
	var top := float(D.RIVER[D.FALLS_LIP][2])
	var bot := float(D.RIVER[D.FALLS_LIP + 1][2])
	var dir := (b - a).normalized()
	var nrm := Vector2(-dir.y, dir.x)
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var UV := PackedVector2Array()
	var C := PackedColorArray()
	var I := PackedInt32Array()
	var rows := 24
	var cols := 9
	var length := a.distance_to(b)
	for j in rows + 1:
		var t := float(j) / rows
		var c := a.lerp(b, t)
		var ground := Terrain.height(c.x, c.y)
		var y := maxf(ground + 0.45, lerpf(top, bot, t * t))
		if t > 0.95:
			y = lerpf(y, bot, (t - 0.95) / 0.05)
		var width := lerpf(D.RIVER_WIDTH * 0.75, D.RIVER_WIDTH * 1.0, t)
		for i in cols:
			var u := float(i) / (cols - 1) * 2.0 - 1.0
			var p := c + nrm * u * width * 0.5
			var yy := y + (1.0 - u * u) * 0.25
			P.append(Vector3(p.x, yy, p.y))
			N.append(Vector3(dir.x, 0.6, dir.y).normalized())
			UV.append(Vector2(float(i) / (cols - 1), t))
			C.append(Color(1, 1, 1, 1))
	for j in rows:
		for i in cols - 1:
			var q := j * cols + i
			I.append_array([q, q + 1, q + cols, q + 1, q + cols + 1, q + cols])
	var m := ArrayMesh.new()
	m.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, _arrays(P, N, C, UV, I))
	m.surface_set_material(0, Assets.mat_waterfall)
	return m
