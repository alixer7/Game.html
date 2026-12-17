class_name Terrain
extends RefCounted
## Runtime terrain: samples the baked height/colour maps (bilinear) and builds
## chunk meshes (vertex-coloured clay) + HeightMapShape3D collision.
## Thread-safe after load_maps() (read-only data).

const D = preload("res://src/world/world_def.gd")
const MAP_DIR := "res://generated/world/"

static var heights := PackedFloat32Array()
static var colors := PackedByteArray()
static var loaded := false
static var _noise: FastNoiseLite

static func load_maps() -> bool:
	if loaded:
		return true
	if not ResourceLoader.exists(MAP_DIR + "height.res"):
		push_error("Terrain maps missing: run tools/bake_world.gd")
		return false
	var himg: Image = load(MAP_DIR + "height.res")
	var cimg: Image = load(MAP_DIR + "color.res")
	heights = himg.get_data().to_float32_array()
	colors = cimg.get_data()
	_noise = FastNoiseLite.new()
	_noise.seed = 5
	_noise.frequency = 0.08
	loaded = true
	return true

static func _hs(ix: int, iz: int) -> float:
	ix = clampi(ix, 0, D.N - 1)
	iz = clampi(iz, 0, D.N - 1)
	return heights[iz * D.N + ix]

static func height(x: float, z: float) -> float:
	var fx := (x + D.HALF) / D.RES
	var fz := (z + D.HALF) / D.RES
	var ix := floori(fx)
	var iz := floori(fz)
	var tx := fx - ix
	var tz := fz - iz
	var a := _hs(ix, iz)
	var b := _hs(ix + 1, iz)
	var c := _hs(ix, iz + 1)
	var d := _hs(ix + 1, iz + 1)
	# triangle-consistent interpolation (matches the mesh diagonal)
	if tx + tz <= 1.0:
		return a + (b - a) * tx + (c - a) * tz
	return d + (c - d) * (1.0 - tx) + (b - d) * (1.0 - tz)

static func normal(x: float, z: float) -> Vector3:
	var e := D.RES
	var hx := height(x + e, z) - height(x - e, z)
	var hz := height(x, z + e) - height(x, z - e)
	return Vector3(-hx, 2.0 * e, -hz).normalized()

static func _cs(ix: int, iz: int) -> Color:
	ix = clampi(ix, 0, D.N - 1)
	iz = clampi(iz, 0, D.N - 1)
	var i := (iz * D.N + ix) * 4
	return Color8(colors[i], colors[i + 1], colors[i + 2], colors[i + 3])

static func color(x: float, z: float) -> Color:
	var fx := (x + D.HALF) / D.RES
	var fz := (z + D.HALF) / D.RES
	var ix := floori(fx)
	var iz := floori(fz)
	var tx := fx - ix
	var tz := fz - iz
	var top := _cs(ix, iz).lerp(_cs(ix + 1, iz), tx)
	var bot := _cs(ix, iz + 1).lerp(_cs(ix + 1, iz + 1), tx)
	return top.lerp(bot, tz)

static func ground_class(x: float, z: float) -> int:
	## 0 grass, 64 sand, 128 road/paved, 192 field, 255 rock (nearest sample)
	var ix := clampi(roundi((x + D.HALF) / D.RES), 0, D.N - 1)
	var iz := clampi(roundi((z + D.HALF) / D.RES), 0, D.N - 1)
	return colors[(iz * D.N + ix) * 4 + 3]

# -----------------------------------------------------------------------------
# Chunk mesh
# -----------------------------------------------------------------------------
static func chunk_mesh(cx: int, cz: int, step := 1, skirt := true) -> ArrayMesh:
	## Mesh for chunk (cx, cz) using every `step`-th heightfield sample.
	## Vertex colour RGB albedo, A = AO (darker in creases). Skirts hide LOD cracks.
	var size := D.CHUNK
	var cells := int(size / (D.RES * step))
	var x0 := cx * size
	var z0 := cz * size
	var n := cells + 1
	var P := PackedVector3Array()
	var Nn := PackedVector3Array()
	var C := PackedColorArray()
	var UV := PackedVector2Array()
	var I := PackedInt32Array()
	var sd := D.RES * step
	for j in n:
		for i in n:
			var x := x0 + i * sd
			var z := z0 + j * sd
			var h := height(x, z)
			P.append(Vector3(x, h, z))
			var nr := normal(x, z)
			Nn.append(nr)
			var c := color(x, z)
			# clay irregularity + curvature AO
			var hn := (height(x - 6.0, z) + height(x + 6.0, z) + height(x, z - 6.0) + height(x, z + 6.0)) * 0.25
			var crease := clampf((hn - h) * 0.12, -0.12, 0.25)
			var v := 0.96 + 0.06 * _noise.get_noise_2d(x, z)
			c = Color(c.r * v, c.g * v, c.b * v, clampf(1.0 - crease, 0.6, 1.0))
			C.append(c)
			UV.append(Vector2(0.0, 0.0))
	for j in cells:
		for i in cells:
			var a := j * n + i
			var b := a + 1
			var c2 := a + n
			var d := c2 + 1
			# clockwise when seen from above (Godot front faces are CW)
			I.append_array([a, b, c2, b, d, c2])
	if skirt:
		var edges := [[0, 1, 0], [n * (n - 1), 1, 0], [0, n, 1], [n - 1, n, 1]]
		for e in edges:
			var start: int = e[0]
			var stride: int = e[1]
			var base := P.size()
			for k in n:
				var src := start + k * stride
				P.append(P[src] - Vector3(0, 1.5 * step, 0))
				Nn.append(Nn[src])
				C.append(C[src] * Color(0.9, 0.9, 0.9, 1.0))
				UV.append(Vector2.ZERO)
			for k in n - 1:
				var s0 := start + k * stride
				var s1 := start + (k + 1) * stride
				var t0 := base + k
				var t1 := base + k + 1
				# double-sided skirt strip
				I.append_array([s0, s1, t0, s1, t1, t0, s0, t0, s1, s1, t0, t1])
	var arr := []
	arr.resize(Mesh.ARRAY_MAX)
	arr[Mesh.ARRAY_VERTEX] = P
	arr[Mesh.ARRAY_NORMAL] = Nn
	arr[Mesh.ARRAY_COLOR] = C
	arr[Mesh.ARRAY_TEX_UV] = UV
	arr[Mesh.ARRAY_INDEX] = I
	var m := ArrayMesh.new()
	m.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arr, [], {}, Mesh.ARRAY_FLAG_COMPRESS_ATTRIBUTES)
	return m

static func chunk_shape(cx: int, cz: int) -> HeightMapShape3D:
	## Collision for a chunk at full resolution. Place the CollisionShape3D at the chunk
	## centre with a uniform scale of RES (heights are stored divided by RES).
	var cells := int(D.CHUNK / D.RES)
	var n := cells + 1
	var data := PackedFloat32Array()
	data.resize(n * n)
	var x0 := cx * D.CHUNK
	var z0 := cz * D.CHUNK
	for j in n:
		for i in n:
			data[j * n + i] = height(x0 + i * D.RES, z0 + j * D.RES) / D.RES
	var s := HeightMapShape3D.new()
	s.map_width = n
	s.map_depth = n
	s.map_data = data
	return s

static func far_mesh(step := 8) -> ArrayMesh:
	## Whole-world low resolution terrain (horizon), slightly lowered so streamed
	## chunks always draw on top of it.
	var cells := int(D.HALF * 2.0 / (D.RES * step))
	var n := cells + 1
	var P := PackedVector3Array()
	var Nn := PackedVector3Array()
	var C := PackedColorArray()
	var I := PackedInt32Array()
	var sd := D.RES * step
	for j in n:
		for i in n:
			var x := -D.HALF + i * sd
			var z := -D.HALF + j * sd
			P.append(Vector3(x, height(x, z) - 0.6, z))
			Nn.append(normal(x, z))
			var c := color(x, z)
			c.a = 1.0
			C.append(c)
	for j in cells:
		for i in cells:
			var a := j * n + i
			I.append_array([a, a + 1, a + n, a + 1, a + n + 1, a + n])
	var arr := []
	arr.resize(Mesh.ARRAY_MAX)
	arr[Mesh.ARRAY_VERTEX] = P
	arr[Mesh.ARRAY_NORMAL] = Nn
	arr[Mesh.ARRAY_COLOR] = C
	arr[Mesh.ARRAY_INDEX] = I
	var m := ArrayMesh.new()
	m.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arr, [], {}, Mesh.ARRAY_FLAG_COMPRESS_ATTRIBUTES)
	return m
