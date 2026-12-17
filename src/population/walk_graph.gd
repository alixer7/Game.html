class_name WalkGraph
extends RefCounted
## Pedestrian network for the crowd: every street corridor and avenue of the city,
## the roads to the outlying sites, walkways through the landmarks (bazaar lanes,
## mosque and library courtyards, palace garden, falls garden, harbour quay) and
## the bridges over the canal. Routing uses the engine's AStar2D (C++).
## Also collects points of interest (markets, fountains, benches, courtyards...)
## and house doors, which drive the daily routines of the population.

const D = preload("res://src/world/world_def.gd")
const CELL := 12.0
const MERGE := 3.0

var astar := AStar2D.new()
var pts := PackedVector2Array()
var half_w := PackedFloat32Array()
var _hash := {}
var bridges: Array = []         # [centre: Vector2, yaw, half: Vector2, deck_y]
var pois := {}                  # kind -> Array of {p: Vector2, node: int, yaw: float}
var homes: Array = []           # {p: Vector2 (door), node: int, yaw: float}
var _home_hash := {}            # Vector2i (48 m cells) -> Array of home indices
var layout: CityLayout

## Walkways inside landmarks, local coordinates (all landmarks have yaw 0).
## The first and last point of every polyline marked "link" is joined to the street network.
const LANDMARK_PATHS := {
	"bazaar": [
		[[0, -50], [0, -17], [0, 0], [0, 17], [0, 50]],
		[[-52, 0], [-22, 0], [0, 0], [22, 0], [52, 0]],
		[[-33.5, -28.5], [33.5, -28.5], [33.5, 28.5], [-33.5, 28.5], [-33.5, -28.5]],
		[[-18, -13], [18, -13], [18, 13], [-18, 13], [-18, -13]],
	],
	"great_mosque": [
		[[0, 50], [0, 39], [0, 24], [0, 12], [0, -12]],
		[[-24, 22], [-24, 2], [0, 2], [24, 2], [24, 22], [0, 24], [-24, 22]],
	],
	"palace": [
		[[4, 66], [4, 50], [0, 44], [0, 18], [0, -8], [0, -12]],
		[[-46, 18], [-24, 18], [0, 18], [24, 18], [46, 18]],
		[[-46, -6], [0, -6], [46, -6]],
		[[-46, 42], [0, 44], [46, 42]],
		[[-46, -6], [-46, 18], [-46, 42]],
		[[46, -6], [46, 18], [46, 42]],
		[[-46, 18], [-64, 18]],
		[[46, 18], [64, 18]],
	],
	"library": [
		[[-38, 0], [-28, 0], [-14, 0], [0, 0]],
		[[-14, -18], [14, -18], [14, 18], [-14, 18], [-14, -18]],
	],
	"barracks": [
		[[4, 4], [34, 4], [56, 4]],
		[[4, 4], [4, 29], [4, 48]],
		[[-22, -16], [30, -16], [30, 25], [-22, 25], [-22, -16]],
	],
	"harbour": [
		[[-150, 20], [-96, 20], [-48, 20], [0, 20], [48, 20], [96, 20], [150, 20]],
		[[-96, 20], [-96, 44]], [[0, 20], [0, 44]], [[96, 20], [96, 44]],
		[[0, -36], [0, 20]], [[-60, -24], [-60, 20]], [[60, -24], [60, 20]],
	],
}

## Points of interest inside landmarks (local): kind -> list of [x, z, yaw]
const LANDMARK_POIS := {
	"bazaar": {"market": [[-14, -8, 0], [-6, -9, 0], [6, -9, 0], [14, -8, 0], [-14, 8, PI], [-6, 9, PI], [6, 9, PI], [14, 8, PI],
		[-33.5, -12, 1.57], [33.5, 12, -1.57], [-10, -28.5, 0], [10, 28.5, PI], [0, -3, 0], [0, 3, PI]],
		"fountain": [[0, 0, 0]]},
	"great_mosque": {"mosque": [[-8, 6, PI], [8, 6, PI], [-14, -6, PI], [14, -6, PI], [0, -6, PI], [-6, 16, PI], [6, 16, PI]],
		"fountain": [[0, 12, 0]]},
	"palace": {"garden": [[-24, 18, 0], [24, 18, 0], [0, 30, 0], [-36, 6, 0], [36, 30, 0], [0, 6, 0]], "fountain": [[0, 18, 0]],
		"guard_post": [[4, 50, 0], [-60, 18, 0], [60, 18, 0], [0, -10, 0]]},
	"library": {"library": [[-10, -12, 0], [10, -12, 0], [-10, 12, PI], [10, 12, PI], [0, -16, 0]], "fountain": [[0, 0, 0]]},
	"barracks": {"training": [[-10, 0, 0], [0, 10, 0], [14, -6, 0], [20, 14, 0], [-14, 16, 0], [8, -10, 0]], "guard_post": [[56, 4, 0], [4, 48, 0]]},
	"harbour": {"harbour": [[-120, 18, PI], [-70, 18, PI], [-30, 14, PI], [-24, 14, PI], [-18, 14, PI], [30, 18, PI], [80, 18, PI], [120, 18, PI], [-96, 40, PI], [96, 40, PI], [0, 40, PI]]},
}

func build(l: CityLayout) -> void:
	layout = l
	var t0 := Time.get_ticks_msec()
	for b in l.buildings:
		if b.kind == "bridge":
			var bp: Vector3 = b.p
			bridges.append([Vector2(bp.x, bp.z), float(b.yaw), Vector2(float(b.spec.w) * 0.5, float(b.spec.length) * 0.5), bp.y])
	var streets := []
	for s in l._road_segs:
		streets.append([s[0], s[1], float(s[2]) * 2.0, 0])
	for r: Rect2 in l.corridors:
		var c := r.get_center()
		if r.size.x < r.size.y:
			streets.append([Vector2(c.x, r.position.y), Vector2(c.x, r.end.y), r.size.x, 0])
		else:
			streets.append([Vector2(r.position.x, c.y), Vector2(r.end.x, c.y), r.size.y, 0])
	for r in D.ROADS:
		if not r.get("out", false):
			continue
		var rp: Array = r.pts
		for i in rp.size() - 1:
			streets.append([rp[i], rp[i + 1], float(r.w), 1])
	for st in streets:
		_add_street(st[0], st[1], st[2], st[3])
	for e in l.landmarks:
		var id: String = e.get("id", "")
		if LANDMARK_PATHS.has(id):
			_add_landmark(e, id)
	_falls_paths()
	_villages()
	_collect_pois()
	_collect_homes()
	print("[walk] %d nodes, %d homes, pois %s in %d ms" % [pts.size(), homes.size(), _poi_counts(), Time.get_ticks_msec() - t0])

func _poi_counts() -> Dictionary:
	var d := {}
	for k: String in pois:
		d[k] = (pois[k] as Array).size()
	return d

# -----------------------------------------------------------------------------
# Construction
# -----------------------------------------------------------------------------
func _cell(p: Vector2) -> Vector2i:
	return Vector2i(floori(p.x / CELL), floori(p.y / CELL))

func nearest(p: Vector2, max_d := 20.0) -> int:
	var best := -1
	var bd := max_d * max_d
	var c := _cell(p)
	var r := int(ceil(max_d / CELL))
	for dx in range(-r, r + 1):
		for dz in range(-r, r + 1):
			var cell: PackedInt32Array = _hash.get(c + Vector2i(dx, dz), PackedInt32Array())
			for i in cell:
				var d := pts[i].distance_squared_to(p)
				if d < bd:
					bd = d
					best = i
	return best

func _node(p: Vector2, hw: float) -> int:
	var i := nearest(p, MERGE)
	if i >= 0:
		half_w[i] = maxf(half_w[i], hw)
		return i
	i = pts.size()
	pts.append(p)
	half_w.append(hw)
	astar.add_point(i, p)
	var c := _cell(p)
	var arr: PackedInt32Array = _hash.get(c, PackedInt32Array())
	arr.append(i)
	_hash[c] = arr
	return i

func _connect(a: int, b: int) -> void:
	if a >= 0 and b >= 0 and a != b and not astar.are_points_connected(a, b):
		astar.connect_points(a, b)

func on_bridge(p: Vector2) -> int:
	for i in bridges.size():
		var br: Array = bridges[i]
		var l := CityLayout._rot(p - (br[0] as Vector2), -float(br[1]))
		var h: Vector2 = br[2]
		if absf(l.x) <= h.x and absf(l.y) <= h.y + 0.5:
			return i
	return -1

func in_water(p: Vector2) -> bool:
	if Terrain.height(p.x, p.y) < D.SEA + 0.15:
		return true
	var ri := D.river_info(p)
	if float(ri[0]) < D.RIVER_WIDTH * 0.5 + 0.8 and on_bridge(p) < 0:
		return true
	var oasis: Vector2 = D.SITES.oasis
	return p.distance_to(oasis) < D.OASIS_POND_R + 1.0

func walkable(p: Vector2, city: bool) -> bool:
	if in_water(p):
		return false
	if city and layout._point_blocked(p):
		return false
	return true

func _add_street(a: Vector2, b: Vector2, w: float, kind: int) -> void:
	var step := 4.0 if kind == 0 else 8.0
	var n := maxi(1, int(ceil(a.distance_to(b) / step)))
	var prev := -1
	var prev_p := a
	for k in n + 1:
		var p := a.lerp(b, float(k) / n)
		var city := D.in_city(p, -6.0)
		if not walkable(p, city):
			prev = -1
			continue
		var id := _node(p, w * 0.5)
		if prev >= 0 and walkable((prev_p + p) * 0.5, city):
			_connect(prev, id)
		prev = id
		prev_p = p

func _polyline(points: Array, link: bool, link_d := 26.0) -> void:
	var first := -1
	var last := -1
	var prev := -1
	for k in points.size():
		var p: Vector2 = points[k]
		if k > 0:
			var q: Vector2 = points[k - 1]
			var n := maxi(1, int(ceil(q.distance_to(p) / 4.0)))
			for m in range(1, n):
				var id := _node(q.lerp(p, float(m) / n), 1.5)
				_connect(prev, id)
				prev = id
		var id2 := _node(p, 1.8)
		_connect(prev, id2)
		prev = id2
		if k == 0:
			first = id2
		last = id2
	if link:
		for e in [first, last]:
			_link_out(e, link_d)

func _link_out(id: int, max_d: float) -> void:
	## Join a walkway end to the closest node that is not already its neighbour.
	var p := pts[id]
	var best := -1
	var bd := max_d * max_d
	var c := _cell(p)
	var r := int(ceil(max_d / CELL))
	var conn := astar.get_point_connections(id)
	for dx in range(-r, r + 1):
		for dz in range(-r, r + 1):
			for i: int in _hash.get(c + Vector2i(dx, dz), PackedInt32Array()):
				if i == id or i in conn:
					continue
				var d := pts[i].distance_squared_to(p)
				if d < bd and d > 0.5:
					bd = d
					best = i
	if best >= 0:
		_connect(id, best)

func _add_landmark(e: Dictionary, id: String) -> void:
	var o := Vector2((e.p as Vector3).x, (e.p as Vector3).z)
	for line: Array in LANDMARK_PATHS[id]:
		var wpts := []
		for q: Array in line:
			wpts.append(o + Vector2(q[0], q[1]))
		_polyline(wpts, true)
	if id == "bazaar":
		for st: Array in Landmarks.bazaar_stalls():
			var sp: Vector3 = st[0]
			var b := Basis(Vector3.UP, float(st[1]))
			var front := b * Vector3(0, 0, 1)
			var seller := sp + b * Vector3(0, 0, -1.25)
			var buyer := sp + b * Vector3(0, 0, 1.55)
			_poi("stall", o + Vector2(seller.x, seller.z), atan2(-front.x, -front.z))
			_poi("stall_buyer", o + Vector2(buyer.x, buyer.z), atan2(front.x, front.z))
	if LANDMARK_POIS.has(id):
		var pd: Dictionary = LANDMARK_POIS[id]
		for kind: String in pd:
			for q: Array in pd[kind]:
				_poi(kind, o + Vector2(q[0], q[1]), float(q[2]))

func _falls_paths() -> void:
	var pool := Vector2(D.RIVER[D.FALLS_LIP + 1][0], D.RIVER[D.FALLS_LIP + 1][1])
	for arc: Vector2 in [Vector2(-0.3, 0.3), Vector2(0.7, 1.3)]:
		var line := []
		for k in 7:
			var a := PI * lerpf(arc.x, arc.y, k / 6.0)
			line.append(pool + Vector2(cos(a), sin(a)) * 19.0)
		_polyline(line, true, 30.0)
		_poi("garden", line[3], 0.0)
		_poi("garden", line[1], 0.0)

func _villages() -> void:
	for e in layout.landmarks:
		if e.kind != "village" and e.kind != "oasis" and e.kind != "camp":
			continue
		var o := Vector2((e.p as Vector3).x, (e.p as Vector3).z)
		var r: float = float(e.spec.get("r", 30.0)) * 0.45 if e.kind != "oasis" else D.OASIS_POND_R + 7.0
		var line := []
		for k in 9:
			var a := TAU * k / 8.0
			line.append(o + Vector2(cos(a), sin(a)) * r)
		_polyline(line, false)
		_link_out(nearest(line[0], 5.0), 90.0)
		var kind := "village" if e.kind == "village" else ("oasis" if e.kind == "oasis" else "camp")
		for k in 4:
			_poi(kind, o + Vector2(cos(k * 1.7), sin(k * 1.7)) * r * 0.6, k * 1.7)

var _poi_id := 0

func _poi(kind: String, p: Vector2, yaw: float) -> void:
	var n := nearest(p, 30.0)
	if n < 0:
		return
	if not pois.has(kind):
		pois[kind] = []
	_poi_id += 1
	pois[kind].append({"p": p, "node": n, "yaw": yaw, "id": _poi_id, "kind": kind})

func _collect_pois() -> void:
	for pr in layout.props:
		var k: String = pr.kind
		var pp: Vector3 = pr.p
		var p := Vector2(pp.x, pp.z)
		if not D.in_city(p, -60.0):
			continue
		match k:
			"fountain", "fountain_small", "well":
				_poi("fountain", p, 0.0)
			"bench":
				_poi("bench", p, float(pr.get("yaw", 0.0)))
	for r: Rect2 in layout.plazas:
		_poi("square", r.get_center(), 0.0)

func _collect_homes() -> void:
	for b in layout.buildings:
		if b.kind != "house":
			continue
		var bp: Vector3 = b.p
		var yaw: float = b.yaw
		var door := Vector2(bp.x, bp.z) + CityLayout._rot(Vector2(0, -(float(b.spec.d) * 0.5 + 0.6)), yaw)
		var n := nearest(door, 9.0)
		if b.spec.get("shop", false) and n >= 0:
			# shopkeeper spot in front of the shop opening, facing the street
			var out := CityLayout._rot(Vector2(0, -1), yaw)
			_poi("shop", Vector2(bp.x, bp.z) + CityLayout._rot(Vector2(0, -(float(b.spec.d) * 0.5 + 1.0)), yaw), atan2(-out.x, -out.y))
		if n >= 0:
			var hc := Vector2i(floori(door.x / 48.0), floori(door.y / 48.0))
			if not _home_hash.has(hc):
				_home_hash[hc] = []
			_home_hash[hc].append(homes.size())
			homes.append({"p": door, "node": n, "yaw": yaw})

# -----------------------------------------------------------------------------
# Queries
# -----------------------------------------------------------------------------
func height_at(p: Vector2) -> float:
	var bi := on_bridge(p) if not bridges.is_empty() else -1
	if bi >= 0:
		var br: Array = bridges[bi]
		var l := CityLayout._rot(p - (br[0] as Vector2), -float(br[1]))
		var h: Vector2 = br[2]
		var t := clampf((l.y + h.y) / (2.0 * h.y), 0.0, 1.0)
		return maxf(float(br[3]) + 1.2 * sin(PI * t), Terrain.height(p.x, p.y))
	return Terrain.height(p.x, p.y)

func route(from: Vector2, to_node: int) -> PackedInt64Array:
	## Node ids from the node nearest to `from` to `to_node` (empty if unreachable).
	var a := nearest(from, 25.0)
	if a < 0 or to_node < 0:
		return PackedInt64Array()
	return astar.get_id_path(a, to_node)

func random_node_near(p: Vector2, r_min: float, r_max: float, rng: RandomNumberGenerator) -> int:
	for attempt in 12:
		var a := rng.randf() * TAU
		var q := p + Vector2(cos(a), sin(a)) * rng.randf_range(r_min, r_max)
		var n := nearest(q, 10.0)
		if n >= 0 and astar.get_point_connections(n).size() > 0:
			return n
	return -1

func pois_near(kind: String, near: Vector2, max_d: float) -> Array:
	var out := []
	for q in pois.get(kind, []):
		if (q.p as Vector2).distance_to(near) < max_d:
			out.append(q)
	return out

func pick_poi(kind: String, near: Vector2, max_d: float, rng: RandomNumberGenerator) -> Dictionary:
	var arr: Array = pois.get(kind, [])
	if arr.is_empty():
		return {}
	var cand := []
	for q in arr:
		if (q.p as Vector2).distance_to(near) < max_d:
			cand.append(q)
	if cand.is_empty():
		return {}
	return cand[rng.randi() % cand.size()]

func pick_home(near: Vector2, max_d: float, rng: RandomNumberGenerator, min_d := 0.0) -> Dictionary:
	var c := Vector2i(floori(near.x / 48.0), floori(near.y / 48.0))
	var r := int(ceil(max_d / 48.0))
	var cand := []
	for dx in range(-r, r + 1):
		for dz in range(-r, r + 1):
			for i: int in _home_hash.get(c + Vector2i(dx, dz), []):
				var d := (homes[i].p as Vector2).distance_to(near)
				if d < max_d and d >= min_d:
					cand.append(i)
	if cand.is_empty():
		return {}
	return homes[cand[rng.randi() % cand.size()]]
