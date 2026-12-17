class_name CityLayout
extends RefCounted
## Deterministic generator for the city of Al-Qamar.
##   * a city-wide street grid whose segments jog at every crossing (medina feel),
##   * blocks filled with perimeter lots around private courtyards (+ cut-through alleys),
##   * frontage lots lining the avenues (shops with awnings),
##   * reserved landmark zones, plazas, canal quays, city walls / towers / gates,
##   * street furniture and courtyard gardens.
## Everything is stored as plain entries bucketed per world chunk; meshes are
## built later (and on worker threads) by ChunkBuilder.

const D = preload("res://src/world/world_def.gd")
const HASH := 16.0

var buildings: Array = []      # {kind, p: Vector3, yaw, spec, half: Vector2}
var props: Array = []          # {kind, p: Vector3, yaw, s, seed}
var chunks: Dictionary = {}    # Vector2i -> {"b": [...], "p": [...]}
var corridors: Array = []      # Rect2 street corridors of the grid
var plazas: Array = []         # Rect2 open squares
var reserved: Array = []       # [Rect2, id]
var landmarks: Array = []      # {id, kind, p, yaw, spec}
var rng := RandomNumberGenerator.new()

var _obbs: Array = []          # [center: Vector2, half: Vector2, yaw]
var _hash: Dictionary = {}     # Vector2i -> PackedInt32Array of obb indices
var _road_segs: Array = []     # [a, b, half_width]
var _river_segs: Array = []    # [a, b]

const DISTRICT_STYLE := {
	"res_w": {"floors": [0.3, 0.5, 0.2], "cols": [0, 1, 2, 3, 6, 7], "trims": [0, 1, 2, 3, 5], "balcony": 0.3, "dome": 0.08, "lot": [5.5, 9.5], "depth": [7.0, 10.0]},
	"res_c": {"floors": [0.55, 0.4, 0.05], "cols": [1, 5, 3, 7, 0], "trims": [3, 4, 0, 6], "balcony": 0.15, "dome": 0.05, "lot": [5.0, 8.5], "depth": [6.5, 9.0]},
	"res_e": {"floors": [0.3, 0.5, 0.2], "cols": [0, 2, 3, 6, 7, 1], "trims": [0, 1, 2, 5], "balcony": 0.3, "dome": 0.1, "lot": [5.5, 9.5], "depth": [7.0, 10.0]},
	"res_n": {"floors": [0.15, 0.55, 0.3], "cols": [2, 4, 0, 6], "trims": [0, 1, 5], "balcony": 0.4, "dome": 0.12, "lot": [6.0, 10.0], "depth": [7.5, 10.5]},
	"wealthy": {"floors": [0.0, 0.55, 0.45], "cols": [2, 4, 6, 3], "trims": [0, 1, 5, 6], "balcony": 0.55, "dome": 0.25, "lot": [8.0, 13.0], "depth": [9.0, 13.0]},
	"bazaar": {"floors": [0.4, 0.55, 0.05], "cols": [0, 1, 7, 5, 6], "trims": [3, 4, 0, 6], "balcony": 0.2, "dome": 0.05, "lot": [5.0, 8.0], "depth": [7.0, 9.0]},
	"mosque": {"floors": [0.2, 0.6, 0.2], "cols": [2, 4, 0], "trims": [0, 1, 5], "balcony": 0.3, "dome": 0.1, "lot": [6.0, 10.0], "depth": [7.0, 10.0]},
	"library": {"floors": [0.1, 0.6, 0.3], "cols": [2, 4, 6], "trims": [1, 0, 5], "balcony": 0.35, "dome": 0.15, "lot": [6.0, 10.0], "depth": [7.0, 10.0]},
	"barracks": {"floors": [0.4, 0.6, 0.0], "cols": [1, 7, 5], "trims": [3, 4], "balcony": 0.0, "dome": 0.0, "lot": [7.0, 12.0], "depth": [8.0, 11.0]},
	"falls": {"floors": [0.2, 0.6, 0.2], "cols": [2, 4, 6], "trims": [0, 1, 2], "balcony": 0.4, "dome": 0.2, "lot": [7.0, 11.0], "depth": [8.0, 11.0]},
	"citadel": {"floors": [0.0, 0.5, 0.5], "cols": [2, 4], "trims": [0, 1], "balcony": 0.4, "dome": 0.3, "lot": [8.0, 12.0], "depth": [9.0, 12.0]},
}

# -----------------------------------------------------------------------------
func generate(seed_value := 7) -> void:
	rng.seed = seed_value
	for r in D.ROADS:
		if r.get("out", false):
			continue
		var pts: Array = r.pts
		for i in pts.size() - 1:
			_road_segs.append([pts[i], pts[i + 1], float(r.w) * 0.5])
	for i in range(D.FALLS_LIP + 1, D.RIVER.size() - 1):
		var a := Vector2(D.RIVER[i][0], D.RIVER[i][1])
		var b := Vector2(D.RIVER[i + 1][0], D.RIVER[i + 1][1])
		_river_segs.append([a, b])
	_reserve_landmarks()
	_walls()
	var grid := _grid()
	_bridges(grid)
	_frontage()
	_fill_blocks(grid)
	_canal_props()
	_avenue_props()
	_outskirts()
	_compute_exposure()
	_bucket()

func _point_blocked(q: Vector2) -> bool:
	var key := Vector2i(floori(q.x / HASH), floori(q.y / HASH))
	var cell: PackedInt32Array = _hash.get(key, PackedInt32Array())
	for i in cell:
		var o: Array = _obbs[i]
		var l := _rot(q - (o[0] as Vector2), -float(o[2]))
		var h: Vector2 = o[1]
		if absf(l.x) <= h.x + 0.05 and absf(l.y) <= h.y + 0.05:
			return true
	for r in reserved:
		if (r[0] as Rect2).has_point(q) and String(r[1]) != "square" and not String(r[1]).begins_with("gate"):
			return true
	return false

func _compute_exposure() -> void:
	## A facade is exposed when the space just in front of any part of it is free.
	for b in buildings:
		if b.kind != "house":
			continue
		var c := Vector2(b.p.x, b.p.z)
		var half: Vector2 = b.half
		var yaw: float = b.yaw
		var ex := [false, false, false, false]
		var normals := [Vector2(0, -1), Vector2(1, 0), Vector2(0, 1), Vector2(-1, 0)]
		for face in 4:
			var n: Vector2 = normals[face]
			var t := Vector2(-n.y, n.x)
			var dn := half.y if face % 2 == 0 else half.x
			var dt := half.x if face % 2 == 0 else half.y
			for s: float in [-0.65, 0.0, 0.65]:
				var q := c + _rot(n * (dn + 1.2) + t * (s * dt), yaw)
				if not _point_blocked(q):
					ex[face] = true
					break
		ex[0] = true
		b.spec.exposed = ex

func _bucket() -> void:
	chunks.clear()
	for b in buildings:
		var p: Vector3 = b.p
		var k := D.chunk_of(Vector2(p.x, p.z))
		if not chunks.has(k):
			chunks[k] = {"b": [], "p": []}
		chunks[k].b.append(b)
	for pr in props:
		var p: Vector3 = pr.p
		var k := D.chunk_of(Vector2(p.x, p.z))
		if not chunks.has(k):
			chunks[k] = {"b": [], "p": []}
		chunks[k].p.append(pr)

# -----------------------------------------------------------------------------
# Geometry helpers
# -----------------------------------------------------------------------------
static func _rot(v: Vector2, yaw: float) -> Vector2:
	## Rotation matching Basis(UP, yaw) applied to (x, 0, z).
	var c := cos(yaw)
	var s := sin(yaw)
	return Vector2(v.x * c + v.y * s, -v.x * s + v.y * c)

static func obb_corners(c: Vector2, half: Vector2, yaw: float) -> PackedVector2Array:
	var out := PackedVector2Array()
	for s: Vector2 in [Vector2(-1, -1), Vector2(1, -1), Vector2(1, 1), Vector2(-1, 1)]:
		out.append(c + _rot(Vector2(half.x * s.x, half.y * s.y), yaw))
	return out

static func _seg_aabb_dist(a: Vector2, b: Vector2, half: Vector2) -> float:
	## Distance between segment ab and the box [-half, half] (2D).
	# intersection test (Liang-Barsky)
	var d := b - a
	var t0 := 0.0
	var t1 := 1.0
	var hit := true
	for ax in 2:
		var p := -d[ax]
		var q := a[ax] + half[ax]
		for pass_i in 2:
			if pass_i == 1:
				p = d[ax]
				q = half[ax] - a[ax]
			if absf(p) < 1e-9:
				if q < 0.0:
					hit = false
			else:
				var r := q / p
				if p < 0.0:
					t0 = maxf(t0, r)
				else:
					t1 = minf(t1, r)
	if hit and t0 <= t1:
		return 0.0
	var best := INF
	for e: Vector2 in [a, b]:
		var cl := Vector2(clampf(e.x, -half.x, half.x), clampf(e.y, -half.y, half.y))
		best = minf(best, e.distance_to(cl))
	for s: Vector2 in [Vector2(-1, -1), Vector2(1, -1), Vector2(1, 1), Vector2(-1, 1)]:
		var corner := Vector2(half.x * s.x, half.y * s.y)
		best = minf(best, float(D.seg_dist(corner, a, b)[0]))
	return best

static func seg_obb_dist(a: Vector2, b: Vector2, c: Vector2, half: Vector2, yaw: float) -> float:
	var la := _rot(a - c, -yaw)
	var lb := _rot(b - c, -yaw)
	return _seg_aabb_dist(la, lb, half)

static func _obb_overlap(c1: Vector2, h1: Vector2, y1: float, c2: Vector2, h2: Vector2, y2: float) -> bool:
	var axes := [_rot(Vector2(1, 0), y1), _rot(Vector2(0, 1), y1), _rot(Vector2(1, 0), y2), _rot(Vector2(0, 1), y2)]
	var p1 := obb_corners(c1, h1, y1)
	var p2 := obb_corners(c2, h2, y2)
	for ax: Vector2 in axes:
		var mn1 := INF
		var mx1 := -INF
		var mn2 := INF
		var mx2 := -INF
		for q in p1:
			var v := q.dot(ax)
			mn1 = minf(mn1, v)
			mx1 = maxf(mx1, v)
		for q in p2:
			var v := q.dot(ax)
			mn2 = minf(mn2, v)
			mx2 = maxf(mx2, v)
		if mx1 <= mn2 + 0.02 or mx2 <= mn1 + 0.02:
			return false
	return true

func _obb_aabb(c: Vector2, half: Vector2, yaw: float) -> Rect2:
	var pts := obb_corners(c, half, yaw)
	var r := Rect2(pts[0], Vector2.ZERO)
	for q in pts:
		r = r.expand(q)
	return r

func _free(c: Vector2, half: Vector2, yaw: float, margin := 0.0, road_gap := 0.6, check_corridors := false) -> bool:
	var corners := obb_corners(c, half, yaw)
	for q in corners:
		if not D.in_city(q, 8.0):
			return false
	var bb := _obb_aabb(c, half, yaw)
	for r in reserved:
		if (r[0] as Rect2).intersects(bb):
			return false
	if check_corridors:
		for r: Rect2 in corridors:
			if r.intersects(bb.grow(-0.3)):
				return false
	for s in _road_segs:
		if seg_obb_dist(s[0], s[1], c, half, yaw) < float(s[2]) + road_gap:
			return false
	for s in _river_segs:
		if seg_obb_dist(s[0], s[1], c, half, yaw) < D.RIVER_WIDTH * 0.5 + 3.5:
			return false
	# flat ground only
	var hmin := INF
	var hmax := -INF
	for q in corners:
		var h := Terrain.height(q.x, q.y)
		hmin = minf(hmin, h)
		hmax = maxf(hmax, h)
	var hc := Terrain.height(c.x, c.y)
	hmin = minf(hmin, hc)
	hmax = maxf(hmax, hc)
	if hmax - hmin > 1.2:
		return false
	# other buildings
	var k0 := Vector2i(floori(bb.position.x / HASH), floori(bb.position.y / HASH))
	var k1 := Vector2i(floori(bb.end.x / HASH), floori(bb.end.y / HASH))
	for kx in range(k0.x, k1.x + 1):
		for kz in range(k0.y, k1.y + 1):
			var cell: PackedInt32Array = _hash.get(Vector2i(kx, kz), PackedInt32Array())
			for i in cell:
				var o: Array = _obbs[i]
				if _obb_overlap(c, half + Vector2(margin, margin), yaw, o[0], o[1], o[2]):
					return false
	return true

func _claim(c: Vector2, half: Vector2, yaw: float) -> void:
	var i := _obbs.size()
	_obbs.append([c, half, yaw])
	var bb := _obb_aabb(c, half, yaw)
	var k0 := Vector2i(floori(bb.position.x / HASH), floori(bb.position.y / HASH))
	var k1 := Vector2i(floori(bb.end.x / HASH), floori(bb.end.y / HASH))
	for kx in range(k0.x, k1.x + 1):
		for kz in range(k0.y, k1.y + 1):
			var key := Vector2i(kx, kz)
			var cell: PackedInt32Array = _hash.get(key, PackedInt32Array())
			cell.append(i)
			_hash[key] = cell

func _ground(c: Vector2, half: Vector2, yaw: float) -> float:
	var h := INF
	for q in obb_corners(c, half, yaw):
		h = minf(h, Terrain.height(q.x, q.y))
	return minf(h, Terrain.height(c.x, c.y))

func add_prop(kind: String, p: Vector2, yaw := 0.0, s := 1.0, y := INF) -> void:
	var hy := Terrain.height(p.x, p.y) if y == INF else y
	props.append({"kind": kind, "p": Vector3(p.x, hy, p.y), "yaw": yaw, "s": s, "seed": rng.randi()})

# -----------------------------------------------------------------------------
# Landmark reservations (the builders live in Landmarks)
# -----------------------------------------------------------------------------
func _landmark(id: String, kind: String, p: Vector2, yaw: float, rect: Rect2, spec := {}) -> void:
	reserved.append([rect, id])
	var y := Terrain.height(p.x, p.y)
	var e := {"kind": kind, "p": Vector3(p.x, y, p.y), "yaw": yaw, "spec": spec, "half": rect.size * 0.5, "id": id}
	landmarks.append(e)
	buildings.append(e)

func _reserve_landmarks() -> void:
	# Citadel: palace complex on the plateau
	_landmark("palace", "palace", Vector2(-4, -213), 0.0, Rect2(-112, -276, 216, 126))
	# Great Mosque complex + forecourt
	_landmark("great_mosque", "mosque", Vector2(-60, -62), 0.0, Rect2(-104, -108, 88, 92))
	plazas.append(Rect2(-80, -16, 60, 20))
	# Grand Bazaar: covered market halls + open market square
	_landmark("bazaar", "bazaar", Vector2(-70, 73), 0.0, Rect2(-120, 30, 100, 86))
	# House of Knowledge (library + madrasa)
	_landmark("library", "library", Vector2(258, -212), 0.0, Rect2(222, -262, 72, 104))
	# Guard barracks, training yard and stables
	_landmark("barracks", "barracks", Vector2(-237, 186), 0.0, Rect2(-292, 140, 110, 92))
	# Garden of the Falls (rock, pool, terraces)
	_landmark("falls_garden", "falls_garden", Vector2(162, -228), 0.0, Rect2(112, -276, 100, 96))
	# gate approaches
	for g in D.GATES:
		var gp: Vector2 = D.GATES[g].p
		var out: Vector2 = D.GATES[g].out
		var c := gp - out * 12.0
		var half := Vector2(13, 13)
		reserved.append([Rect2(c - half, half * 2.0), "gate_" + g])
	# small squares
	for c: Vector2 in [Vector2(-200, -60), Vector2(200, 120), Vector2(-60, 190), Vector2(100, -60), Vector2(-230, -200), Vector2(240, 60)]:
		var half := Vector2(rng.randf_range(9, 13), rng.randf_range(9, 13))
		var r := Rect2(c - half, half * 2.0)
		reserved.append([r, "square"])
		plazas.append(r)
		add_prop("fountain" if rng.randf() < 0.6 else "well", c)
		for k in 4:
			var a := TAU * k / 4.0 + 0.6
			add_prop("tree_round" if rng.randf() < 0.6 else "palm", c + Vector2(cos(a), sin(a)) * minf(half.x, half.y) * 0.7, rng.randf() * TAU, rng.randf_range(0.85, 1.15))

# -----------------------------------------------------------------------------
# City walls
# -----------------------------------------------------------------------------
func _walls() -> void:
	var mn := D.CITY_MIN
	var mx := D.CITY_MAX
	var corners := [Vector2(mn.x, mn.y), Vector2(mx.x, mn.y), Vector2(mx.x, mx.y), Vector2(mn.x, mx.y)]
	for i in 4:
		var a: Vector2 = corners[i]
		var b: Vector2 = corners[(i + 1) % 4]
		var dir := (b - a).normalized()
		var length := a.distance_to(b)
		# gates on this side
		var cuts := []
		for g in D.GATES:
			var gp: Vector2 = D.GATES[g].p
			if absf((gp - a).cross(dir)) < 1.0:
				cuts.append([(gp - a).dot(dir), g])
		cuts.sort_custom(func(x: Array, y: Array) -> bool: return x[0] < y[0])
		# tower positions every ~58 m, never inside a gate
		var n := int(length / 58.0)
		var towers := []
		for k in n + 1:
			towers.append(length * float(k) / n)
		var t := 0.0
		var stops := []
		for c in cuts:
			stops.append([float(c[0]) - 15.5, float(c[0]) + 15.5, c[1]])
		var spans := []
		var cur := 0.0
		for s in stops:
			spans.append([cur, s[0]])
			cur = s[1]
		spans.append([cur, length])
		for sp in spans:
			var s0: float = sp[0]
			var s1: float = sp[1]
			# split long spans into ~30 m wall pieces (one entry each, for chunking)
			var pieces := maxi(1, int((s1 - s0) / 30.0))
			for k in pieces:
				var u0 := lerpf(s0, s1, float(k) / pieces)
				var u1 := lerpf(s0, s1, float(k + 1) / pieces)
				var pa := a + dir * u0
				var pb := a + dir * u1
				var mid := (pa + pb) * 0.5
				var e := {"kind": "wall", "p": Vector3(mid.x, Terrain.height(mid.x, mid.y), mid.y), "yaw": 0.0,
					"spec": {"a": Vector3(pa.x, Terrain.height(pa.x, pa.y), pa.y), "b": Vector3(pb.x, Terrain.height(pb.x, pb.y), pb.y), "h": 10.0}, "half": Vector2(u1 - u0, 3.2) * 0.5}
				buildings.append(e)
		for u: float in towers:
			var inside_gate := false
			for s in stops:
				if u > float(s[0]) - 4.0 and u < float(s[1]) + 4.0:
					inside_gate = true
			if inside_gate:
				continue
			var p: Vector2 = a + dir * u
			buildings.append({"kind": "tower", "p": Vector3(p.x, Terrain.height(p.x, p.y), p.y), "yaw": 0.0, "spec": {"r": 4.2 if (u < 1.0 or u > length - 1.0) else 3.6, "h": 14.5}, "half": Vector2(4.5, 4.5)})
		for c in cuts:
			var gp2: Vector2 = a + dir * float(c[0])
			var g_out: Vector2 = D.GATES[c[1]].out
			buildings.append({"kind": "gate", "p": Vector3(gp2.x, Terrain.height(gp2.x, gp2.y), gp2.y), "yaw": atan2(g_out.x, g_out.y), "spec": {"id": c[1]}, "half": Vector2(16, 6), "id": "gate_" + String(c[1])})
	# keep the wall walk (pomerium) clear: claimed via in_city margin in _free()

# -----------------------------------------------------------------------------
# Street grid
# -----------------------------------------------------------------------------
func _grid() -> Dictionary:
	var xs := []
	var x := D.CITY_MIN.x + 10.0
	while x < D.CITY_MAX.x - 20.0:
		xs.append(x)
		x += rng.randf_range(32.0, 44.0)
	xs.append(D.CITY_MAX.x - 10.0)
	var zs := []
	var z := D.CITY_MIN.y + 10.0
	while z < D.CITY_MAX.y - 20.0:
		zs.append(z)
		z += rng.randf_range(30.0, 42.0)
	zs.append(D.CITY_MAX.y - 10.0)
	var wx := []
	for i in xs.size():
		var r := rng.randf()
		wx.append(6.0 if r < 0.55 else (4.6 if r < 0.85 else 3.4))
	var wz := []
	for j in zs.size():
		var r := rng.randf()
		wz.append(6.0 if r < 0.55 else (4.6 if r < 0.85 else 3.4))
	# outermost lines are the wall-side streets: wide
	wx[0] = 6.0
	wx[wx.size() - 1] = 6.0
	wz[0] = 6.0
	wz[wz.size() - 1] = 6.0
	# per-segment jogs
	var jx := []
	for i in xs.size():
		var row := []
		for j in zs.size():
			row.append(0.0 if i == 0 or i == xs.size() - 1 else rng.randf_range(-3.5, 3.5))
		jx.append(row)
	var jz := []
	for j in zs.size():
		var row := []
		for i in xs.size():
			row.append(0.0 if j == 0 or j == zs.size() - 1 else rng.randf_range(-3.5, 3.5))
		jz.append(row)
	var blocks := []
	for i in xs.size() - 1:
		for j in zs.size() - 1:
			var l: float = xs[i] + jx[i][j] + wx[i] * 0.5
			var r: float = xs[i + 1] + jx[i + 1][j] - wx[i + 1] * 0.5
			var t: float = zs[j] + jz[j][i] + wz[j] * 0.5
			var b: float = zs[j + 1] + jz[j + 1][i] - wz[j + 1] * 0.5
			blocks.append(Rect2(l, t, r - l, b - t))
	# street corridors (for frontage gaps)
	for i in xs.size():
		for j in zs.size() - 1:
			var cx: float = xs[i] + jx[i][j]
			corridors.append(Rect2(cx - wx[i] * 0.5, zs[j] - 3.0, wx[i], zs[j + 1] - zs[j] + 6.0))
	for j in zs.size():
		for i in xs.size() - 1:
			var cz: float = zs[j] + jz[j][i]
			corridors.append(Rect2(xs[i] - 3.0, cz - wz[j] * 0.5, xs[i + 1] - xs[i] + 6.0, wz[j]))
	return {"blocks": blocks, "xs": xs, "zs": zs}

# -----------------------------------------------------------------------------
# Building specs
# -----------------------------------------------------------------------------
func _style(c: Vector2) -> Dictionary:
	var dist := D.district_at(c)
	return DISTRICT_STYLE.get(dist, DISTRICT_STYLE.res_e)

func _pick_floors(st: Dictionary) -> int:
	var f: Array = st.floors
	var r := rng.randf()
	if r < float(f[0]):
		return 1
	if r < float(f[0]) + float(f[1]):
		return 2
	return 3

func _house(c: Vector2, w: float, d: float, yaw: float, exposed: Array, shop := false, floors_override := 0) -> bool:
	var half := Vector2(w, d) * 0.5
	if not _free(c, half, yaw, -0.02):
		return false
	_claim(c, half, yaw)
	var st := _style(c)
	var floors := floors_override if floors_override > 0 else _pick_floors(st)
	var cols: Array = st.cols
	var trims: Array = st.trims
	var spec := {
		"w": w, "d": d, "floors": floors, "h": 3.3 * floors + 0.3,
		"seed": rng.randi(),
		"col": BuildingKit.WALL_COLS[cols[rng.randi() % cols.size()]],
		"trim": BuildingKit.TRIM_COLS[trims[rng.randi() % trims.size()]],
		"exposed": exposed,
		"balcony": 1 if (floors >= 2 and rng.randf() < float(st.balcony)) else 0,
		"beams": rng.randf() < 0.35,
		"crenel": rng.randf() < 0.12,
		"dome": rng.randf() < float(st.dome) and w > 6.0 and d > 6.0,
		"upper": floors >= 2 and rng.randf() < 0.18 and w > 6.5 and d > 6.5,
		"roof_props": rng.randf() < 0.6,
		"painted_door": rng.randf() < 0.4,
		"awning": shop or rng.randf() < 0.12,
		"shop": shop,
	}
	# exterior stair on an exposed side (never on the front)
	if floors <= 2 and rng.randf() < 0.22:
		for f in [1, 3, 2]:
			if exposed[f]:
				spec.stairs_face = f
				break
	var y := _ground(c, half, yaw)
	buildings.append({"kind": "house", "p": Vector3(c.x, y, c.y), "yaw": yaw, "spec": spec, "half": half})
	return true

# -----------------------------------------------------------------------------
# Frontage along avenues
# -----------------------------------------------------------------------------
func _frontage() -> void:
	for r in D.ROADS:
		if r.get("out", false) or r.id == "citadel_in" or r.id == "falls_walk":
			continue
		var pts: Array = r.pts
		var hw: float = float(r.w) * 0.5
		for i in pts.size() - 1:
			var a: Vector2 = pts[i]
			var b: Vector2 = pts[i + 1]
			var dir := (b - a).normalized()
			var length := a.distance_to(b)
			var nrm := Vector2(-dir.y, dir.x)
			for side: float in [-1.0, 1.0]:
				var u := rng.randf_range(0.0, 4.0)
				while u < length - 4.0:
					var w := rng.randf_range(6.0, 10.0)
					var d := rng.randf_range(8.0, 11.0)
					var c := a + dir * (u + w * 0.5) + nrm * side * (hw + 0.8 + d * 0.5)
					# front (local -Z) must face the road: outward normal = -nrm*side
					var face := -nrm * side
					var yaw := atan2(-face.x, -face.y)
					if _free(c, Vector2(w, d) * 0.5, yaw, 0.0, 0.6, true):
						var shop := rng.randf() < 0.55
						_house(c, w, d, yaw, [true, false, false, false], shop, 2 if rng.randf() < 0.6 else 3)
						u += w
					else:
						u += 2.0

# -----------------------------------------------------------------------------
# Blocks: perimeter lots around courtyards
# -----------------------------------------------------------------------------
func _fill_blocks(grid: Dictionary) -> void:
	for blk: Rect2 in grid.blocks:
		if blk.size.x < 8.0 or blk.size.y < 8.0:
			continue
		var c := blk.get_center()
		if not D.in_city(c, 10.0):
			continue
		var st := _style(c)
		var lot_rng: Array = st.lot
		var dep_rng: Array = st.depth
		var W := blk.size.x
		var H := blk.size.y
		# occasional open square
		if rng.randf() < 0.04 and W < 40.0 and H < 40.0:
			var ok := true
			for r in reserved:
				if (r[0] as Rect2).intersects(blk):
					ok = false
			if ok:
				plazas.append(blk)
				add_prop("fountain" if rng.randf() < 0.5 else "well", c)
				for k in 4:
					var corner := blk.position + Vector2(blk.size.x * (0.2 if k % 2 == 0 else 0.8), blk.size.y * (0.2 if k < 2 else 0.8))
					add_prop("tree_round" if rng.randf() < 0.5 else "palm", corner, rng.randf() * TAU, rng.randf_range(0.8, 1.2))
				continue
		var dn := minf(rng.randf_range(dep_rng[0], dep_rng[1]), H * 0.5)
		var ds := minf(rng.randf_range(dep_rng[0], dep_rng[1]), H * 0.5)
		var courtyard := H - dn - ds >= 5.0 and W >= 18.0
		if not courtyard:
			dn = H * 0.5
			ds = H * 0.5
		var de := minf(rng.randf_range(dep_rng[0], dep_rng[1]), W * 0.5 - 2.0)
		var dw := minf(rng.randf_range(dep_rng[0], dep_rng[1]), W * 0.5 - 2.0)
		# cut-through alley column
		var alley_x := -1.0
		if courtyard and rng.randf() < 0.35:
			alley_x = blk.position.x + W * rng.randf_range(0.3, 0.7)
		# north edge (fronts face -Z: yaw 0) and south edge (fronts face +Z: yaw PI)
		for edge in 2:
			var depth := dn if edge == 0 else ds
			var zc := blk.position.y + depth * 0.5 if edge == 0 else blk.end.y - depth * 0.5
			var yaw := 0.0 if edge == 0 else PI
			var x0 := blk.position.x
			var lots := _split(W, lot_rng[0], lot_rng[1])
			var xx := x0
			for li in lots.size():
				var lw: float = lots[li]
				var cx := xx + lw * 0.5
				xx += lw
				if alley_x > 0.0 and absf(cx - alley_x) < lw * 0.5 + 0.1:
					continue
				var d := depth - rng.randf_range(0.0, 1.2) if courtyard else depth
				var cz := zc - (depth - d) * 0.5 * (1.0 if edge == 0 else -1.0)
				var first := li == 0
				var last := li == lots.size() - 1
				# exposed faces in local frame: 0 front, 1 +X, 2 back, 3 -X (local +X = world +X for yaw 0, -X for yaw PI)
				var left_end := first if edge == 0 else last
				var right_end := last if edge == 0 else first
				var exposed := [true, right_end, courtyard, left_end]
				_house(Vector2(cx, cz), lw - 0.04, d, yaw, exposed)
		if courtyard:
			var z0 := blk.position.y + dn
			var z1 := blk.end.y - ds
			for edge in 2:
				var depth := dw if edge == 0 else de
				var xc := blk.position.x + depth * 0.5 if edge == 0 else blk.end.x - depth * 0.5
				var yaw := PI * 0.5 if edge == 0 else -PI * 0.5
				var lots := _split(z1 - z0, lot_rng[0], lot_rng[1])
				var zz := z0
				for li in lots.size():
					var lw: float = lots[li]
					var cz := zz + lw * 0.5
					zz += lw
					var d := depth - rng.randf_range(0.0, 1.0)
					var cx := xc - (depth - d) * 0.5 * (1.0 if edge == 0 else -1.0)
					_house(Vector2(cx, cz), lw - 0.04, d, yaw, [true, false, true, false])
			# courtyard garden
			var inner := Rect2(blk.position.x + dw + 1.0, z0 + 1.0, W - dw - de - 2.0, z1 - z0 - 2.0)
			if inner.size.x > 3.0 and inner.size.y > 3.0:
				_courtyard(inner)

func _split(length: float, mn: float, mx: float) -> Array:
	var out := []
	var rest := length
	while rest > mx:
		var w := rng.randf_range(mn, mx)
		out.append(w)
		rest -= w
	if rest >= mn * 0.75 or out.is_empty():
		out.append(rest)
	else:
		out[out.size() - 1] = float(out[out.size() - 1]) + rest
	return out

func _courtyard(r: Rect2) -> void:
	var c := r.get_center()
	var roll := rng.randf()
	if roll < 0.35:
		add_prop("tree_round" if rng.randf() < 0.5 else "tree_orange", c, rng.randf() * TAU, rng.randf_range(0.8, 1.1))
	elif roll < 0.55:
		add_prop("palm", c, rng.randf() * TAU, rng.randf_range(0.8, 1.1))
	elif roll < 0.7:
		add_prop("well", c)
	elif roll < 0.82:
		add_prop("fountain_small", c)
	for k in rng.randi_range(1, 4):
		var p := Vector2(rng.randf_range(r.position.x, r.end.x), rng.randf_range(r.position.y, r.end.y))
		if p.distance_to(c) < 1.8:
			continue
		var kinds := ["pot_plant", "jar", "bush", "bush_flower", "crate", "laundry"]
		add_prop(kinds[rng.randi() % kinds.size()], p, rng.randf() * TAU, rng.randf_range(0.8, 1.2))

# -----------------------------------------------------------------------------
# Outside the walls
# -----------------------------------------------------------------------------
func _site(kind: String, id: String, p: Vector2, spec := {}, half := Vector2(30, 30)) -> void:
	var e := {"kind": kind, "p": Vector3(p.x, Terrain.height(p.x, p.y), p.y), "yaw": 0.0, "spec": spec, "half": half, "id": id}
	buildings.append(e)
	landmarks.append(e)

func _outskirts() -> void:
	var S: Dictionary = D.SITES
	_site("harbour", "harbour", Vector2(0, 420), {}, Vector2(175, 40))
	_site("mole", "lighthouse", Vector2(192, 493), {"a": Vector3(175, 0, 446), "b": Vector3(210, 0, 540)}, Vector2(10, 50))
	_site("oasis", "oasis", S.oasis, {}, Vector2(45, 45))
	_site("village", "desert_village", S.desert_village, {"desert": true, "houses": 14, "r": 44.0})
	_site("village", "farm_village_a", S.farm_village_a, {"houses": 12, "r": 40.0})
	_site("village", "farm_village_b", S.farm_village_b, {"houses": 10, "r": 38.0})
	_site("ruins", "desert_ruins", S.desert_ruins, {"r": 30.0})
	_site("ruins", "mountain_ruins", S.mountain_ruins, {"r": 26.0})
	_site("camp", "bandit_hideout", S.bandit_hideout, {"r": 24.0})
	_site("camp", "invader_camp", S.invader_camp, {"invaders": true, "r": 40.0}, Vector2(45, 45))
	_site("watchtower", "watchtower_n", S.watchtower_n, {}, Vector2(5, 5))
	# oasis palms
	var oc: Vector2 = S.oasis
	for k in 26:
		var a := rng.randf() * TAU
		var r := rng.randf_range(D.OASIS_POND_R + 3.0, 30.0)
		add_prop("palm" if k % 4 != 0 else "palm_tall", oc + Vector2(cos(a), sin(a)) * r, rng.randf() * TAU, rng.randf_range(0.85, 1.2))
	# orchards: rows of orange and olive trees
	var orc: Vector2 = S.orchards
	for i in 9:
		for j in 7:
			var p := orc + Vector2(-36.0 + i * 9.0 + rng.randf_range(-0.6, 0.6), -27.0 + j * 9.0 + rng.randf_range(-0.6, 0.6))
			add_prop("tree_orange" if (i + j) % 3 != 0 else "tree_olive", p, rng.randf() * TAU, rng.randf_range(0.85, 1.1))
	# palm grove
	var pg: Vector2 = S.palm_grove
	for k in 70:
		var a := rng.randf() * TAU
		var r := sqrt(rng.randf()) * 48.0
		add_prop("palm" if k % 3 != 0 else "palm_tall", pg + Vector2(cos(a), sin(a)) * r, rng.randf() * TAU, rng.randf_range(0.8, 1.2))
	# village surroundings
	for v: String in ["farm_village_a", "farm_village_b", "desert_village"]:
		var vc: Vector2 = S[v]
		for k in 14:
			var a := rng.randf() * TAU
			var r := rng.randf_range(46.0, 62.0)
			var kind := "palm" if v == "desert_village" else ("tree_olive" if k % 2 == 0 else "tree_round")
			add_prop(kind, vc + Vector2(cos(a), sin(a)) * r, rng.randf() * TAU, rng.randf_range(0.85, 1.15))

# -----------------------------------------------------------------------------
# Bridges where streets cross the canal
# -----------------------------------------------------------------------------
static func _seg_intersect(a: Vector2, b: Vector2, c: Vector2, d: Vector2) -> Variant:
	return Geometry2D.segment_intersects_segment(a, b, c, d)

func _bridges(grid: Dictionary) -> void:
	var streets := []   # [a, b, width]
	for s in _road_segs:
		streets.append([s[0], s[1], float(s[2]) * 2.0])
	var xs: Array = grid.xs
	var zs: Array = grid.zs
	for r: Rect2 in corridors:
		var c := r.get_center()
		if r.size.x < r.size.y:
			streets.append([Vector2(c.x, r.position.y), Vector2(c.x, r.end.y), r.size.x])
		else:
			streets.append([Vector2(r.position.x, c.y), Vector2(r.end.x, c.y), r.size.y])
	var placed: Array[Vector2] = []
	for st in streets:
		for rs in _river_segs:
			var hit: Variant = _seg_intersect(st[0], st[1], rs[0], rs[1])
			if hit == null:
				continue
			var p: Vector2 = hit
			if not D.in_city(p, 12.0):
				continue
			var near := false
			for q in placed:
				if q.distance_to(p) < 10.0:
					near = true
			if near:
				continue
			placed.append(p)
			var dir: Vector2 = ((st[1] as Vector2) - (st[0] as Vector2)).normalized()
			var length := D.RIVER_WIDTH + 7.0
			var e1 := p - dir * length * 0.5
			var e2 := p + dir * length * 0.5
			var y := maxf(Terrain.height(e1.x, e1.y), Terrain.height(e2.x, e2.y))
			var w := clampf(float(st[2]), 3.2, 9.0)
			var e := {"kind": "bridge", "p": Vector3(p.x, y, p.y), "yaw": atan2(dir.x, dir.y), "spec": {"length": length, "w": w}, "half": Vector2(w, length) * 0.5, "id": "bridge"}
			buildings.append(e)
			_claim(p, Vector2(w * 0.5, length * 0.5), atan2(dir.x, dir.y))

# -----------------------------------------------------------------------------
# Street furniture
# -----------------------------------------------------------------------------
func _canal_props() -> void:
	for s in _river_segs:
		var a: Vector2 = s[0]
		var b: Vector2 = s[1]
		if not D.in_city(a, 6.0) and not D.in_city(b, 6.0):
			continue
		var dir := (b - a).normalized()
		var nrm := Vector2(-dir.y, dir.x)
		var length := a.distance_to(b)
		var u := 6.0
		while u < length - 4.0:
			for side: float in [-1.0, 1.0]:
				var p := a + dir * u + nrm * side * (D.RIVER_WIDTH * 0.5 + 2.2)
				if D.in_city(p, 9.0) and _clear_of_roads(p, 2.0):
					add_prop("palm" if rng.randf() < 0.7 else "lamp_post", p, rng.randf() * TAU, rng.randf_range(0.85, 1.15))
			u += rng.randf_range(9.0, 15.0)

func _avenue_props() -> void:
	for s in _road_segs:
		var a: Vector2 = s[0]
		var b: Vector2 = s[1]
		var hw: float = s[2]
		var dir := (b - a).normalized()
		var nrm := Vector2(-dir.y, dir.x)
		var length := a.distance_to(b)
		var u := 5.0
		while u < length - 5.0:
			for side: float in [-1.0, 1.0]:
				var p := a + dir * u + nrm * side * (hw - 0.6)
				if D.in_city(p, 9.0) and _clear_of_reserved(p, 1.0):
					add_prop("lamp_post", p, atan2(nrm.x * side, nrm.y * side))
			u += 22.0

func _clear_of_roads(p: Vector2, gap: float) -> bool:
	for s in _road_segs:
		if float(D.seg_dist(p, s[0], s[1])[0]) < float(s[2]) + gap:
			return false
	return true

func _clear_of_reserved(p: Vector2, gap: float) -> bool:
	for r in reserved:
		if (r[0] as Rect2).grow(gap).has_point(p):
			return false
	return true
