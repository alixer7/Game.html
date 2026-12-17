class_name Outskirts
extends RefCounted
## Builders for everything outside the walls: harbour and lighthouse mole, oasis,
## villages, ruins, bandit hideout, invader camp, watchtower. Same conventions as
## Landmarks (local frame at the entry, body/det/col outputs, col.water = ClayMesh).

const K = preload("res://src/world/kit/building_kit.gd")
const L = preload("res://src/world/kit/landmarks.gd")
const D = preload("res://src/world/world_def.gd")

static func build(kind: String, e: Dictionary, cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(String(e.get("id", kind))) & 0x7fffffff
	match kind:
		"harbour":
			harbour(cm, dm, lod, col, rng, e.p)
		"mole":
			mole(cm, dm, lod, col, e)
		"oasis":
			oasis(cm, dm, lod, col, rng, e.p)
		"village":
			village(cm, dm, lod, col, rng, e)
		"ruins":
			ruins(cm, dm, lod, col, rng, e.p, float(e.spec.get("r", 30.0)))
		"camp":
			camp(cm, dm, lod, col, rng, e)
		"watchtower":
			K.tower(cm, Vector3.ZERO, 3.4, 15.0, lod, Color(0.78, 0.66, 0.52))
			col.cyl.append([Transform3D(Basis.IDENTITY, Vector3(0, 7.0, 0)), 3.4, 16.0])
			if lod == 0:
				_banner(dm, Vector3(0, 16.0, 0), Color(0.2, 0.45, 0.5))

static func _ground(origin: Vector3, p: Vector3) -> float:
	return Terrain.height(origin.x + p.x, origin.z + p.z) - origin.y

static func _house(cm: ClayMesh, dm: ClayMesh, col: Dictionary, lod: int, xf: Transform3D, spec: Dictionary) -> void:
	var o1 := cm.push(xf)
	var o2 := dm.push(xf)
	K.house(cm, spec, lod, dm)
	cm.pop(o1)
	dm.pop(o2)
	for b in K.house_collision(spec):
		col.box.append([xf * Transform3D(b[2], b[0]), b[1]])

static func _spec(rng: RandomNumberGenerator, w: float, d: float, floors: int, cols: Array, extra := {}) -> Dictionary:
	var spec := {"w": w, "d": d, "floors": floors, "h": 3.3 * floors + 0.3, "seed": rng.randi(),
		"col": K.WALL_COLS[cols[rng.randi() % cols.size()]], "trim": K.TRIM_COLS[rng.randi() % K.TRIM_COLS.size()],
		"exposed": [true, true, true, true], "beams": rng.randf() < 0.5, "roof_props": rng.randf() < 0.6,
		"dome": rng.randf() < 0.25 and w > 5.5, "painted_door": rng.randf() < 0.3}
	spec.merge(extra, true)
	return spec

static func _banner(dm: ClayMesh, top: Vector3, c: Color) -> void:
	dm.capsule(top - Vector3(0, 3.5, 0), top, 0.05, 0.04, K.WOOD_DARK, 6, 1)
	dm.sway = 0.6
	dm.quad(top - Vector3(0, 0.1, 0), top + Vector3(1.4, -0.25, 0), top + Vector3(1.3, -0.95, 0), top - Vector3(0, 0.9, 0), c, true)
	dm.sway = 0.0

static func tent(cm: ClayMesh, xf: Transform3D, w: float, d: float, h: float, c: Color, lod: int, open_front := true) -> void:
	## Ridge tent: sloped cloth roof on poles, back wall, optional front flaps.
	var old := cm.push(xf)
	var hw := w * 0.5
	var hd := d * 0.5
	var ridge_a := Vector3(0, h, -hd)
	var ridge_b := Vector3(0, h, hd)
	var eave := h * 0.38
	cm.sway = 0.15
	for s: float in [-1.0, 1.0]:
		var a := Vector3(s * hw, eave, -hd)
		var b := Vector3(s * hw, eave, hd)
		cm.quad(ridge_a, ridge_b, b, a, c if s < 0.0 else c.lightened(0.08), true)
		# side walls hanging to the ground
		cm.quad(a, b, b + Vector3(s * 0.25, -eave, 0), a + Vector3(s * 0.25, -eave, 0), c.darkened(0.12), true)
	# back gable
	cm.quad(Vector3(-hw, eave, -hd), ridge_a, ridge_a, Vector3(hw, eave, -hd), c.darkened(0.06), true)
	cm.quad(Vector3(-hw - 0.25, 0, -hd), Vector3(-hw, eave, -hd), Vector3(hw, eave, -hd), Vector3(hw + 0.25, 0, -hd), c.darkened(0.15), true)
	if not open_front:
		cm.quad(Vector3(-hw - 0.25, 0, hd), Vector3(-hw, eave, hd), Vector3(hw, eave, hd), Vector3(hw + 0.25, 0, hd), c.darkened(0.15), true)
	cm.sway = 0.0
	if lod == 0:
		cm.capsule(Vector3(0, 0, hd + 0.2), Vector3(0, h + 0.3, hd + 0.2), 0.05, 0.05, K.WOOD_DARK, 5, 1)
		cm.capsule(Vector3(0, 0, -hd - 0.2), Vector3(0, h + 0.3, -hd - 0.2), 0.05, 0.05, K.WOOD_DARK, 5, 1)
		# rug at the entrance
		cm.cube(Vector3(0, 0.03, hd - 0.8), Vector3(w * 0.6, 0.04, 1.4), Color(0.62, 0.18, 0.15))
	cm.pop(old)

static func campfire(dm: ClayMesh, p: Vector3) -> void:
	for k in 7:
		var a := TAU * k / 7.0
		dm.sphere(p + Vector3(cos(a) * 0.55, 0.08, sin(a) * 0.55), 0.14, Color(0.55, 0.5, 0.46), 6, 4)
	for k in 3:
		var a := TAU * k / 3.0
		dm.capsule(p + Vector3(cos(a) * 0.35, 0.05, sin(a) * 0.35), p + Vector3(-cos(a) * 0.3, 0.12, -sin(a) * 0.3), 0.06, 0.05, K.WOOD_DARK, 5, 1)
	dm.glow = 1.0
	dm.ellipsoid(p + Vector3(0, 0.35, 0), Vector3(0.22, 0.38, 0.22), Color(1.0, 0.6, 0.2), 6, 4)
	dm.glow = 0.0

static func palisade(dm: ClayMesh, col: Dictionary, a: Vector3, b: Vector3, h := 2.6) -> void:
	var dir := b - a
	var length := Vector2(dir.x, dir.z).length()
	var n := int(length / 0.42)
	for k in n:
		var p := a.lerp(b, (k + 0.5) / n)
		dm.capsule(p - Vector3(0, 0.3, 0), p + Vector3(0, h + (k % 3) * 0.12, 0), 0.17, 0.08, K.WOOD.darkened(0.1 * (k % 2)), 5, 1)
	var mid := (a + b) * 0.5
	col.box.append([Transform3D(Basis(Vector3.UP, atan2(dir.x, dir.z)), mid + Vector3(0, h * 0.5, 0)), Vector3(0.4, h, length)])

# -----------------------------------------------------------------------------
# Harbour (origin on the quay, sea to +Z)
# -----------------------------------------------------------------------------
static func harbour(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, rng: RandomNumberGenerator, origin: Vector3) -> void:
	var edge := 446.0 - origin.z      # quay edge (local z)
	var sea_y := D.SEA - origin.y
	# stone quay wall along the edge
	cm.cube(Vector3(0, (0.3 + sea_y - 3.0) * 0.5, edge - 0.8), Vector3(350, 0.3 - sea_y + 3.0, 1.6), K.STONE.darkened(0.05))
	if lod == 0:
		for k in 24:
			var x := -168.0 + k * 14.6
			dm.capsule(Vector3(x, 0.0, edge - 0.6), Vector3(x, 0.6, edge - 0.6), 0.16, 0.13, Color(0.35, 0.3, 0.28), 6, 2)
	# piers with moored dhows
	for px: float in [-96.0, 0.0, 96.0]:
		var length := 44.0
		var deck_y := 0.15
		cm.cube(Vector3(px, deck_y, edge + length * 0.5), Vector3(5.0, 0.3, length), K.WOOD.lightened(0.05))
		col.box.append([Transform3D(Basis.IDENTITY, Vector3(px, deck_y - 0.4, edge + length * 0.5)), Vector3(5.0, 1.1, length)])
		var nposts := 8 if lod == 0 else 3
		for k in nposts:
			var z := edge + 3.0 + k * (length - 4.0) / (nposts - 1)
			for s: float in [-2.3, 2.3]:
				cm.capsule(Vector3(px + s, sea_y - 3.0, z), Vector3(px + s, deck_y + 0.6, z), 0.18, 0.16, K.WOOD_DARK, 6, 1)
		for s: float in [-1.0, 1.0]:
			if rng.randf() < 0.85:
				dhow(cm, dm, Transform3D(Basis(Vector3.UP, rng.randf_range(-0.08, 0.08)), Vector3(px + s * 8.0, sea_y, edge + 14.0 + rng.randf_range(0.0, 16.0))), rng, lod)
	# warehouses along the back of the quay
	for k in 6:
		var x := -150.0 + k * 60.0 + rng.randf_range(-6, 6)
		if absf(x) < 12.0:
			x += 16.0
		var spec := _spec(rng, rng.randf_range(16.0, 22.0), 12.0, 2, [0, 1, 5, 7], {"shop": true, "awning": rng.randf() < 0.5, "dome": false, "exposed": [true, true, false, true]})
		_house(cm, dm, col, lod, Transform3D(Basis(Vector3.UP, PI), Vector3(x, _ground(origin, Vector3(x, 0, -34)), -34.0)), spec)
	# cranes and cargo
	for cx: float in [-48.0, 48.0]:
		crane(cm, Transform3D(Basis(Vector3.UP, PI * 0.5 if cx < 0.0 else -PI * 0.5), Vector3(cx, 0, edge - 4.0)), lod)
		col.box.append([Transform3D(Basis.IDENTITY, Vector3(cx, 3.0, edge - 4.0)), Vector3(3.0, 6.0, 3.0)])
	if lod == 0:
		for k in 16:
			var p := Vector3(rng.randf_range(-150, 150), 0, rng.randf_range(edge - 22.0, edge - 4.0))
			if absf(p.x) < 10.0:
				continue
			if rng.randf() < 0.5:
				L._crates(dm, p, rng)
			else:
				for m in rng.randi_range(2, 4):
					K.jar(dm, p + Vector3(m * 0.55, 0, rng.randf_range(-0.2, 0.2)), rng.randf_range(1.0, 1.4), Color(0.74, 0.45, 0.3))
		# fish market
		for k in 3:
			L.market_stall(cm, dm, Transform3D(Basis(Vector3.UP, PI), Vector3(-30.0 + k * 6.0, 0, edge - 12.0)), [3, 0, 4][k], lod, rng)

static func dhow(cm: ClayMesh, dm: ClayMesh, xf: Transform3D, rng: RandomNumberGenerator, lod: int) -> void:
	## Lateen-rigged trading boat. Origin at the waterline, bow towards local -Z.
	var old := cm.push(xf)
	var hull := K.WOOD.lightened(0.05)
	var length := rng.randf_range(11.0, 15.0)
	var beam := length * 0.27
	var rows := 9 if lod == 0 else 5
	# hull as stacked rounded rings along the length (lathe-like by hand)
	var ring_pts := []
	for j in rows + 1:
		var t := float(j) / rows
		var z := lerpf(-length * 0.5, length * 0.5, t)
		var wd := beam * 0.5 * pow(sin(PI * clampf(t * 0.96 + 0.02, 0.0, 1.0)), 0.6)
		var depth := 1.3 * pow(sin(PI * clampf(t * 0.9 + 0.05, 0.0, 1.0)), 0.5)
		var sheer := 0.9 + 0.9 * pow(absf(t - 0.45) * 2.0, 2.0)
		ring_pts.append([z, wd, depth, sheer])
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var I := PackedInt32Array()
	var seg := 6
	for r in ring_pts:
		for i in seg + 1:
			var a := PI * float(i) / seg     # 0..PI : starboard top -> keel -> port top
			var x := cos(a) * float(r[1])
			var y := -sin(a) * float(r[2])
			if i == 0 or i == seg:
				y = float(r[3]) * 0.6
			P.append(Vector3(x, y, float(r[0])))
			N.append(Vector3(cos(a), -sin(a) * 0.6, 0).normalized())
	ClayMesh._grid(I, seg, rows)
	cm._emit(P, N, I, hull)
	# reverse side (inside) so the open hull reads from above
	var I2 := PackedInt32Array()
	for t in range(0, I.size(), 3):
		I2.append_array([I[t], I[t + 2], I[t + 1]])
	var N2 := PackedVector3Array()
	for n in N:
		N2.append(-n)
	cm._emit(P, N2, I2, hull.darkened(0.25))
	# deck planks
	cm.cube(Vector3(0, 0.35, 0), Vector3(beam * 0.75, 0.12, length * 0.78), K.WOOD.darkened(0.1))
	# mast, yard and lateen sail
	var mast_top := Vector3(0, 9.0, -length * 0.08)
	cm.capsule(Vector3(0, 0.3, -length * 0.08), mast_top, 0.13, 0.08, K.WOOD_DARK, 6, 1)
	var yard_a := Vector3(0, 3.0, -length * 0.55)
	var yard_b := Vector3(0, 10.5, length * 0.3)
	cm.capsule(yard_a, yard_b, 0.07, 0.05, K.WOOD_DARK, 5, 1)
	var sail := Color(0.95, 0.92, 0.84) if rng.randf() < 0.7 else Color(0.85, 0.55, 0.35)
	cm.sway = 0.2
	cm.quad(yard_a + Vector3(0.1, 0, 0), yard_b + Vector3(0.1, 0, 0), Vector3(0.6, 1.5, length * 0.2), Vector3(0.6, 1.4, -length * 0.25), sail, true)
	cm.sway = 0.0
	if lod == 0:
		# stern cabin and cargo
		dm.rounded_box(xf * Vector3(0, 0.9, length * 0.33), Vector3(beam * 0.6, 1.0, 2.2), 0.1, K.WOOD, 1, xf.basis)
		for k in 3:
			dm.rounded_box(xf * Vector3(rng.randf_range(-0.6, 0.6), 0.75, -length * 0.15 + k * 1.1), Vector3(0.7, 0.7, 0.7), 0.05, K.WOOD.lightened(0.1), 1, xf.basis)
	cm.pop(old)

static func crane(cm: ClayMesh, xf: Transform3D, lod: int) -> void:
	var old := cm.push(xf)
	for s: float in [-1.0, 1.0]:
		cm.capsule(Vector3(s * 1.2, 0, 0), Vector3(0, 7.5, 0), 0.16, 0.12, K.WOOD_DARK, 6, 1)
	cm.capsule(Vector3(0, 7.2, -1.5), Vector3(0, 8.2, 6.0), 0.12, 0.09, K.WOOD, 6, 1)
	if lod == 0:
		cm.capsule(Vector3(0, 8.1, 5.8), Vector3(0, 3.5, 5.8), 0.02, 0.02, Color(0.75, 0.68, 0.5), 4, 1)
		cm.rounded_box(Vector3(0, 3.1, 5.8), Vector3(0.9, 0.8, 0.9), 0.05, K.WOOD.lightened(0.1), 1)
		cm.lathe(PackedVector2Array([Vector2(1.3, 0.0), Vector2(1.3, 1.6), Vector2(0.0, 1.6)]), K.WOOD, 12, Transform3D(Basis(Vector3.FORWARD, PI * 0.5), Vector3(-0.8, 1.3, -0.5)))
	cm.pop(old)

# -----------------------------------------------------------------------------
# Breakwater mole with the lighthouse at its tip (world end points a, b)
# -----------------------------------------------------------------------------
static func mole(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, e: Dictionary) -> void:
	var a: Vector3 = (e.spec.a as Vector3) - (e.p as Vector3)
	var b: Vector3 = (e.spec.b as Vector3) - (e.p as Vector3)
	var top: float = 2.2 - float(e.p.y)
	var dir := b - a
	dir.y = 0.0
	var length := dir.length()
	var yaw := atan2(dir.x, dir.z)
	var basis := Basis(Vector3.UP, yaw)
	var mid := (a + b) * 0.5
	mid.y = 0.0
	cm.wobble = 0.08 if lod == 0 else 0.0
	cm.rounded_box(Vector3(mid.x, top - 5.0, mid.z), Vector3(9.0, 10.0, length), 0.6, K.STONE.darkened(0.12), 1, basis)
	cm.wobble = 0.0
	col.box.append([Transform3D(basis, Vector3(mid.x, top - 5.0, mid.z)), Vector3(9.0, 10.0, length)])
	if lod == 0:
		var n := int(length / 6.0)
		for k in n:
			var p := a.lerp(b, (k + 0.5) / n)
			for s: float in [-1.0, 1.0]:
				var q := p + basis * Vector3(s * 5.2, 0, 0)
				q.y = top - 1.5
				dm.wobble = 0.15
				dm.ellipsoid(q, Vector3(1.6, 1.3, 1.8), Color(0.55, 0.5, 0.46), 8, 5, Basis(Vector3.UP, k * 1.3))
				dm.wobble = 0.0
	# lighthouse on a rocky base at the tip
	var lp := Vector3(b.x, top, b.z)
	cm.cube(lp + Vector3(0, -4.0, 0), Vector3(14, 10, 14), K.STONE.darkened(0.15))
	col.box.append([Transform3D(Basis.IDENTITY, lp + Vector3(0, -4.0, 0)), Vector3(14, 10, 14)])
	lighthouse(cm, dm, lp, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, lp + Vector3(0, 13, 0)), 4.0, 26.0])

static func lighthouse(cm: ClayMesh, dm: ClayMesh, p: Vector3, lod: int) -> void:
	var white := Color(0.95, 0.92, 0.86)
	var band := Color(0.75, 0.32, 0.25)
	var prof := PackedVector2Array([Vector2(4.6, 0.0), Vector2(4.2, 2.0), Vector2(3.4, 22.0), Vector2(4.4, 22.0), Vector2(4.4, 22.8), Vector2(2.8, 22.8)])
	var cols := PackedColorArray([white, white, white, band, band, white])
	cm.lathe(prof, white, 16 if lod == 0 else 8, Transform3D(Basis.IDENTITY, p), cols)
	# lantern room
	cm.glow = 1.0
	cm.lathe(PackedVector2Array([Vector2(2.4, 22.8), Vector2(2.4, 25.2)]), Color(1.0, 0.85, 0.5), 12, Transform3D(Basis.IDENTITY, p))
	cm.glow = 0.0
	K.dome(cm, p + Vector3(0, 25.2, 0), 2.7, band, lod, 0.0, white, false, 0.2)
	if lod == 0:
		for k in 3:
			K.window(dm, Transform3D(Basis(Vector3.UP, k * 2.1), p + Basis(Vector3.UP, k * 2.1) * Vector3(0, 6.0 + k * 5.0, 3.85)), 0.8, 1.4, band, lod)
		dm.torus(p + Vector3(0, 23.6, 0), 4.3, 0.06, Color(0.25, 0.22, 0.2), 20, 3)

# -----------------------------------------------------------------------------
# Oasis: pond, palms, Bedouin tents, well, campfire
# -----------------------------------------------------------------------------
static func oasis(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, rng: RandomNumberGenerator, origin: Vector3) -> void:
	var wy := D.OASIS_WATER - origin.y
	if col.has("water"):
		var wat: ClayMesh = col.water
		wat.disc(Vector3(0, wy, 0), D.OASIS_POND_R + 1.0, Color(0.6, 0.85, 0.8, 1.0), Basis.IDENTITY, false, 28)
	# reeds and stones around the pond
	if lod == 0:
		for k in 30:
			var a := rng.randf() * TAU
			var r := D.OASIS_POND_R + rng.randf_range(-0.5, 2.0)
			var p := Vector3(cos(a) * r, 0, sin(a) * r)
			p.y = _ground(origin, p)
			if k % 3 == 0:
				K.rock(dm, p, rng.randf_range(0.3, 0.6), rng, lod)
			else:
				K.bush(dm, p, rng.randf_range(0.5, 0.8), rng, lod, rng.randf() < 0.3)
	for k in 5:
		var a := TAU * k / 5.0 + 0.4
		var p := Vector3(cos(a) * 34.0, 0, sin(a) * 34.0)
		p.y = _ground(origin, p)
		var c: Color = [Color(0.3, 0.22, 0.18), Color(0.5, 0.36, 0.25), Color(0.62, 0.2, 0.16), Color(0.35, 0.3, 0.26), Color(0.7, 0.55, 0.38)][k]
		tent(cm, Transform3D(Basis(Vector3.UP, -a + PI * 0.5), p), 5.0, 6.5, 2.6, c, lod)
		col.box.append([Transform3D(Basis(Vector3.UP, -a + PI * 0.5), p + Vector3(0, 1.2, 0)), Vector3(5.0, 2.4, 6.5)])
	var cf := Vector3(0, 0, 40.0)
	cf.y = _ground(origin, cf)
	campfire(dm, cf)
	var wp := Vector3(-26, 0, -18)
	wp.y = _ground(origin, wp)
	var ow := cm.push(Transform3D(Basis.IDENTITY, wp))
	var wm := ClayMesh.new()
	PropKit._well(cm, wm, lod)
	cm.pop(ow)
	col.cyl.append([Transform3D(Basis.IDENTITY, wp + Vector3(0, 0.5, 0)), 1.0, 1.0])

# -----------------------------------------------------------------------------
# Villages: clusters of courtyard houses around a well, low wall, palms / fields
# -----------------------------------------------------------------------------
static func village(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, rng: RandomNumberGenerator, e: Dictionary) -> void:
	var desert: bool = e.spec.get("desert", false)
	var n: int = e.spec.get("houses", 12)
	var radius: float = e.spec.get("r", 40.0)
	var cols := [0, 1, 5, 7] if desert else [0, 2, 3, 6]
	var placed: Array = []
	var tries := 0
	while placed.size() < n and tries < 200:
		tries += 1
		var a := rng.randf() * TAU
		var r := rng.randf_range(10.0, radius)
		var p := Vector3(cos(a) * r, 0, sin(a) * r)
		var w := rng.randf_range(5.0, 8.0)
		var d := rng.randf_range(5.0, 7.5)
		var ok := true
		for q in placed:
			if Vector2((q as Vector3).x - p.x, (q as Vector3).z - p.z).length() < 9.5:
				ok = false
				break
		if not ok:
			continue
		placed.append(p)
		p.y = _ground(e.p, p) - 0.1
		var yaw := atan2(-p.x, -p.z) + PI      # door faces the village centre
		var spec := _spec(rng, w, d, 1 if rng.randf() < 0.7 else 2, cols, {"dome": desert and rng.randf() < 0.45, "stairs_face": 1 if rng.randf() < 0.3 else -1})
		if int(spec.stairs_face) < 0:
			spec.erase("stairs_face")
		_house(cm, dm, col, lod, Transform3D(Basis(Vector3.UP, yaw), p), spec)
	# central well + palms + a market stall
	var ow := cm.push(Transform3D(Basis.IDENTITY, Vector3(0, _ground(e.p, Vector3.ZERO), 0)))
	var wm := ClayMesh.new()
	PropKit._well(cm, wm, lod)
	cm.pop(ow)
	col.cyl.append([Transform3D(Basis.IDENTITY, Vector3(0, 0.5, 0)), 1.0, 1.0])
	if lod == 0:
		L.market_stall(cm, dm, Transform3D(Basis.IDENTITY, Vector3(6, _ground(e.p, Vector3(6, 0, 0)), 3)), rng.randi() % 5, lod, rng)
		for k in 4:
			var p := Vector3(rng.randf_range(-8, 8), 0, rng.randf_range(-8, 8))
			if p.length() < 3.0:
				continue
			p.y = _ground(e.p, p)
			L._crates(dm, p, rng)

# -----------------------------------------------------------------------------
# Ruins: broken walls, columns, a fallen dome
# -----------------------------------------------------------------------------
static func ruins(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, rng: RandomNumberGenerator, origin: Vector3, radius: float) -> void:
	var stone := Color(0.78, 0.68, 0.56)
	# enclosure of broken wall pieces
	var n := 14
	for k in n:
		if rng.randf() < 0.3:
			continue
		var a0 := TAU * k / n
		var a1 := TAU * (k + 1) / n
		var p0 := Vector3(cos(a0), 0, sin(a0)) * radius
		var p1 := Vector3(cos(a1), 0, sin(a1)) * radius
		var mid := (p0 + p1) * 0.5
		mid.y = _ground(origin, mid)
		var h := rng.randf_range(1.2, 5.5)
		var dir := p1 - p0
		var b := Basis(Vector3.UP, atan2(dir.x, dir.z))
		cm.wobble = 0.12 if lod == 0 else 0.0
		cm.rounded_box(mid + Vector3(0, h * 0.5 - 0.5, 0), Vector3(1.6, h + 1.0, dir.length() * rng.randf_range(0.6, 1.0)), 0.3, stone.darkened(rng.randf() * 0.1), 1, b)
		cm.wobble = 0.0
		col.box.append([Transform3D(b, mid + Vector3(0, h * 0.5 - 0.5, 0)), Vector3(1.6, h + 1.0, dir.length() * 0.8)])
	# colonnade remains
	for k in 8:
		var p := Vector3(-14.0 + k * 4.0, 0, rng.randf_range(-2, 2))
		p.y = _ground(origin, p)
		var h := rng.randf_range(1.0, 5.0) if k % 3 != 0 else 6.0
		cm.capsule(p, p + Vector3(0, h, 0), 0.45, 0.4, stone, 8, 1)
		col.cyl.append([Transform3D(Basis.IDENTITY, p + Vector3(0, h * 0.5, 0)), 0.45, h])
		if k % 3 == 0:
			cm.rounded_box(p + Vector3(1.9, h + 0.3, 0), Vector3(4.6, 0.6, 1.0), 0.1, stone, 1)
	# half-buried dome
	var dp := Vector3(10, 0, 12)
	dp.y = _ground(origin, dp) - 1.5
	K.dome(cm, dp, 5.0, stone.darkened(0.05), lod, 0.0, stone, false)
	col.cyl.append([Transform3D(Basis.IDENTITY, dp + Vector3(0, 2.0, 0)), 4.6, 4.0])
	# fallen column drums and rubble
	if lod == 0:
		for k in 12:
			var p := Vector3(rng.randf_range(-radius, radius) * 0.7, 0, rng.randf_range(-radius, radius) * 0.7)
			p.y = _ground(origin, p)
			if k % 2 == 0:
				dm.capsule(p + Vector3(0, 0.4, 0), p + Vector3(rng.randf_range(-1.5, 1.5), 0.4, rng.randf_range(-1.5, 1.5)), 0.4, 0.4, stone, 8, 1)
			else:
				K.rock(dm, p, rng.randf_range(0.4, 0.9), rng, lod, stone.darkened(0.1))

# -----------------------------------------------------------------------------
# Camps: bandit hideout (palisade ring, tents, fire) / invader war camp
# -----------------------------------------------------------------------------
static func camp(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, rng: RandomNumberGenerator, e: Dictionary) -> void:
	var invaders: bool = e.spec.get("invaders", false)
	var radius: float = e.spec.get("r", 26.0)
	var cloth := Color(0.32, 0.12, 0.12) if invaders else Color(0.45, 0.36, 0.26)
	# palisade ring with a gate gap at +Z
	var n := 16 if invaders else 12
	for k in n:
		var a0 := TAU * k / n + PI * 0.5 + 0.18
		var a1 := TAU * (k + 1) / n + PI * 0.5 + 0.18
		if k == n - 1:
			continue
		var p0 := Vector3(cos(a0) * radius, 0, sin(a0) * radius)
		var p1 := Vector3(cos(a1) * radius, 0, sin(a1) * radius)
		p0.y = _ground(e.p, p0)
		p1.y = _ground(e.p, p1)
		if lod == 0:
			palisade(dm, col, p0, p1, 2.8 if invaders else 2.3)
		else:
			var mid := (p0 + p1) * 0.5
			var dir := p1 - p0
			cm.cube(mid + Vector3(0, 1.3, 0), Vector3(0.4, 2.6, dir.length()), K.WOOD, Basis(Vector3.UP, atan2(dir.x, dir.z)))
	# tents
	var tents := 9 if invaders else 5
	for k in tents:
		var a := TAU * k / tents
		var r := radius * (0.55 if k % 2 == 0 else 0.68)
		var p := Vector3(cos(a) * r, 0, sin(a) * r)
		p.y = _ground(e.p, p)
		var big := invaders and k % 3 == 0
		tent(cm, Transform3D(Basis(Vector3.UP, -a - PI * 0.5), p), 6.0 if big else 4.2, 7.0 if big else 5.0, 3.4 if big else 2.5, cloth.lightened(0.08 * (k % 3)), lod)
		col.box.append([Transform3D(Basis(Vector3.UP, -a - PI * 0.5), p + Vector3(0, 1.2, 0)), Vector3(4.2, 2.4, 5.0)])
		if invaders and lod == 0 and k % 2 == 0:
			_banner(dm, p + Vector3(0, 6.0, 0), Color(0.55, 0.08, 0.08))
	# camp fire, crates, racks
	var fp := Vector3(0, _ground(e.p, Vector3.ZERO), 0)
	if lod == 0:
		campfire(dm, fp)
		for k in 5:
			var p := Vector3(rng.randf_range(-radius, radius) * 0.4, 0, rng.randf_range(-radius, radius) * 0.4)
			if p.length() < 3.0:
				continue
			p.y = _ground(e.p, p)
			L._crates(dm, p, rng)
		L.weapon_rack(dm, Vector3(radius * 0.3, _ground(e.p, Vector3(radius * 0.3, 0, -4)), -4.0), lod)
	if invaders:
		# command tent and watchtowers
		var cp := Vector3(0, _ground(e.p, Vector3(0, 0, -radius * 0.35)), -radius * 0.35)
		tent(cm, Transform3D(Basis.IDENTITY, cp), 8.0, 10.0, 4.5, Color(0.55, 0.1, 0.1), lod)
		col.box.append([Transform3D(Basis.IDENTITY, cp + Vector3(0, 2.0, 0)), Vector3(8.0, 4.0, 10.0)])
		for s: float in [-1.0, 1.0]:
			var tp := Vector3(s * radius * 0.75, 0, radius * 0.7)
			tp.y = _ground(e.p, tp)
			watch_platform(cm, tp, lod)
			col.box.append([Transform3D(Basis.IDENTITY, tp + Vector3(0, 3.0, 0)), Vector3(3.0, 6.0, 3.0)])

static func watch_platform(cm: ClayMesh, p: Vector3, lod: int) -> void:
	for sx: float in [-1.2, 1.2]:
		for sz: float in [-1.2, 1.2]:
			cm.capsule(p + Vector3(sx, 0, sz), p + Vector3(sx * 0.9, 6.0, sz * 0.9), 0.12, 0.1, K.WOOD_DARK, 5, 1)
	cm.cube(p + Vector3(0, 6.0, 0), Vector3(3.2, 0.25, 3.2), K.WOOD)
	if lod == 0:
		for s: float in [-1.0, 1.0]:
			cm.cube(p + Vector3(s * 1.5, 6.6, 0), Vector3(0.12, 1.0, 3.2), K.WOOD)
			cm.cube(p + Vector3(0, 6.6, s * 1.5), Vector3(3.2, 1.0, 0.12), K.WOOD)
