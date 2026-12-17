class_name Landmarks
extends RefCounted
## Composite builders for the named landmarks of Al-Qamar. Each builder works in
## the landmark's local frame (origin = entry position, ground level there) and
## appends to body (shadow casting), det (details) and col (plain-data collision).

const K = preload("res://src/world/kit/building_kit.gd")
const WHITE := Color(0.95, 0.92, 0.86)
const CREAM := Color(0.93, 0.86, 0.74)
const SAND := Color(0.88, 0.76, 0.6)
const PAVING := Color(0.86, 0.8, 0.7)
const PAVING_DARK := Color(0.78, 0.7, 0.6)

static func build(e: Dictionary, body: ClayMesh, det: ClayMesh, lod: int, col: Dictionary) -> void:
	var xf := Transform3D(Basis(Vector3.UP, float(e.yaw)), e.p)
	var o1 := body.push(xf)
	var o2 := det.push(xf)
	var o3 := Transform3D.IDENTITY
	if col.has("water"):
		o3 = (col.water as ClayMesh).push(xf)
	var c := {"box": [], "cyl": []}
	var dm := det if lod == 0 else body
	match String(e.kind):
		"mosque":
			great_mosque(body, dm, lod, c)
		"palace":
			palace(body, dm, lod, c)
		"bazaar":
			bazaar(body, dm, lod, c)
		"library":
			library(body, dm, lod, c)
		"barracks":
			barracks(body, dm, lod, c)
		"falls_garden":
			falls_garden(body, dm, lod, c, e.p)
		"bridge":
			bridge(body, dm, lod, c, e.spec)
		"harbour", "mole", "oasis", "village", "ruins", "camp", "watchtower":
			if col.has("water"):
				c.water = col.water
			Outskirts.build(String(e.kind), e, body, dm, lod, c)
	body.pop(o1)
	det.pop(o2)
	if col.has("water"):
		(col.water as ClayMesh).pop(o3)
	for b in c.box:
		col.box.append([xf * (b[0] as Transform3D), b[1]])
	for b in c.cyl:
		col.cyl.append([xf * (b[0] as Transform3D), b[1], b[2]])

# -----------------------------------------------------------------------------
# shared pieces
# -----------------------------------------------------------------------------
static func _box(cm: ClayMesh, c: Vector3, size: Vector3, colr: Color, lod: int, r := 0.25, wob := 0.0) -> void:
	if lod == 0:
		cm.wobble = wob
		cm.wobble_freq = 0.3
		cm.rounded_box(c, size, r, colr, 1)
		cm.wobble = 0.0
	else:
		cm.cube(c, size, colr)

static func _solid(cm: ClayMesh, col: Dictionary, c: Vector3, size: Vector3, colr: Color, lod: int, r := 0.25, wob := 0.0) -> void:
	_box(cm, c, size, colr, lod, r, wob)
	col.box.append([Transform3D(Basis.IDENTITY, c), size])

static func _paving(cm: ClayMesh, c: Vector3, size: Vector2, lod: int, colr := PAVING, tile := 2.0) -> void:
	## Paved floor slab with a subtle checker of stone slabs.
	cm.cube(c + Vector3(0, -0.15, 0), Vector3(size.x, 0.36, size.y), colr)
	if lod == 0:
		var nx := int(size.x / tile)
		var nz := int(size.y / tile)
		if nx * nz > 900:
			return
		for i in nx:
			for j in nz:
				if (i + j) % 2 == 0:
					continue
				var p := c + Vector3(-size.x * 0.5 + (i + 0.5) * size.x / nx, 0.035, -size.y * 0.5 + (j + 0.5) * size.y / nz)
				cm.cube(p, Vector3(size.x / nx - 0.08, 0.02, size.y / nz - 0.08), colr.darkened(0.06))

static func _portal(cm: ClayMesh, dm: ClayMesh, xf: Transform3D, w: float, h: float, colr: Color, lod: int, depth := 2.0) -> void:
	## Monumental iwan-style portal: tall framing block with a deep pointed arch and tile band.
	var fw := w + 3.2
	var fh := h + 3.0
	var old := cm.push(xf)
	# frame block with arch cut (two halves) projecting outwards
	var arch := K.arch_poly(w, h, 0.32, 8 if lod == 0 else 4)
	for side: float in [-1.0, 1.0]:
		var poly := PackedVector2Array([Vector2(side * w * 0.5, 0), Vector2(side * fw * 0.5, 0), Vector2(side * fw * 0.5, fh), Vector2(0, fh)])
		var pts := []
		for pt in arch:
			if pt.y > 0.0 and pt.x * side >= -0.001:
				pts.append(pt)
		pts.sort_custom(func(p1: Vector2, p2: Vector2) -> bool: return p1.y > p2.y)
		for pt in pts:
			poly.append(pt)
		cm.extrude(poly, depth, colr, Transform3D(Basis.IDENTITY, Vector3(0, 0, depth * 0.5)), 0.1 if lod == 0 else 0.0, true)
	# recess back wall (dark) + inner door
	cm.extrude(arch, 0.2, colr.darkened(0.2), Transform3D(Basis.IDENTITY, Vector3(0, 0, 0.1)), 0.0, false)
	cm.pop(old)
	if lod == 0:
		var od := dm.push(xf)
		dm.extrude(K.arch_band(w, h, 0.7, 0.32, 8), 0.16, K.TILE, Transform3D(Basis.IDENTITY, Vector3(0, 0, depth + 0.08)), 0.04, false)
		dm.extrude(K.arch_band(w + 1.4, h + 0.7, 0.22, 0.32, 8), 0.2, K.GOLD.darkened(0.15), Transform3D(Basis.IDENTITY, Vector3(0, 0, depth + 0.1)), 0.03, false)
		# rectangular tile frame (alfiz) around the arch
		for s: float in [-1.0, 1.0]:
			dm.cube(Vector3(s * (fw * 0.5 - 0.35), fh * 0.5, depth + 0.06), Vector3(0.5, fh - 0.3, 0.12), K.TILE_DEEP)
		dm.cube(Vector3(0, fh - 0.4, depth + 0.06), Vector3(fw - 0.2, 0.5, 0.12), K.TILE_DEEP)
		# inner door leaves
		dm.extrude(K.arch_poly(w * 0.45, h * 0.5, 0.32, 6), 0.12, K.WOOD, Transform3D(Basis.IDENTITY, Vector3(0, 0, 0.28)), 0.02, false)
		dm.pop(od)

static func _domes_row(cm: ClayMesh, start: Vector3, step: Vector3, n: int, r: float, colr: Color, lod: int) -> void:
	for k in n:
		K.dome(cm, start + step * k, r, colr, lod, 0.0, colr, lod == 0 and r > 1.6)

static func _merlons(dm: ClayMesh, a: Vector3, b: Vector3, colr: Color, size := 0.6) -> void:
	var length := a.distance_to(b)
	var n := int(length / (size * 1.8))
	var dir := (b - a).normalized()
	var yaw := atan2(dir.x, dir.z)
	for k in n:
		var p := a + dir * ((k + 0.5) * length / n)
		dm.rounded_box(p + Vector3(0, size * 0.5, 0), Vector3(size * 0.4, size, size), 0.08, colr, 1, Basis(Vector3.UP, yaw))

static func _tree(cm: ClayMesh, p: Vector3, kind: String, rng: RandomNumberGenerator, lod: int) -> void:
	match kind:
		"palm":
			K.palm(cm, p, rng.randf_range(6.5, 8.5), rng, lod)
		"cypress":
			K.tree(cm, p, rng.randf_range(6.5, 8.5), rng, lod, "cypress")
		_:
			K.tree(cm, p, rng.randf_range(4.0, 5.5), rng, lod, kind)

# -----------------------------------------------------------------------------
# Great Mosque (local: entrance portal faces +Z toward the forecourt)
# -----------------------------------------------------------------------------
static func great_mosque(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 1201
	var W := 72.0
	var Dp := 78.0
	var wall_h := 8.5
	var t := 1.6
	var hall_d := 24.0
	var zf := Dp * 0.5          # front (south) edge
	var zb := -Dp * 0.5         # back (north) edge
	# courtyard paving
	_paving(cm, Vector3(0, 0.05, (zb + hall_d + zf) * 0.5), Vector2(W - 2 * t, zf - zb - hall_d - t), lod, PAVING, 3.0)
	# enclosure walls (front wall split by the portal)
	var portal_w := 8.0
	for s: float in [-1.0, 1.0]:
		var seg_len := (W - portal_w - 6.0) * 0.5
		_solid(cm, col, Vector3(s * (portal_w * 0.5 + 3.0 + seg_len * 0.5), wall_h * 0.5 - 0.5, zf - t * 0.5), Vector3(seg_len, wall_h + 1.0, t), WHITE, lod, 0.2, 0.04)
		_solid(cm, col, Vector3(s * (W * 0.5 - t * 0.5), wall_h * 0.5 - 0.5, (zf + zb) * 0.5), Vector3(t, wall_h + 1.0, Dp), WHITE, lod, 0.2, 0.04)
		if lod == 0:
			_merlons(dm, Vector3(s * (portal_w * 0.5 + 3.0), wall_h, zf - t * 0.5), Vector3(s * (W * 0.5), wall_h, zf - t * 0.5), WHITE)
			_merlons(dm, Vector3(s * (W * 0.5 - t * 0.5), wall_h, zf), Vector3(s * (W * 0.5 - t * 0.5), wall_h, zb + hall_d), WHITE)
			# side entrance on each lateral wall
			K.opening(dm, K.face_xf(1 if s > 0.0 else 3, 8.0 * s, 0.0, W, Dp), 2.6, 4.2, K.TILE, K.OPENING, 0.32, 0.3, lod)
	# main portal (iwan) in the front wall
	var pxf := Transform3D(Basis.IDENTITY, Vector3(0, 0, zf - 1.2))
	_portal(cm, dm, pxf, portal_w - 2.0, 9.0, WHITE, lod, 2.4)
	col.box.append([Transform3D(Basis.IDENTITY, Vector3(-portal_w * 0.5 - 1.0, 6.0, zf)), Vector3(2.6, 12.0, 3.0)])
	col.box.append([Transform3D(Basis.IDENTITY, Vector3(portal_w * 0.5 + 1.0, 6.0, zf)), Vector3(2.6, 12.0, 3.0)])
	col.box.append([Transform3D(Basis.IDENTITY, Vector3(0, 11.0, zf)), Vector3(portal_w, 3.0, 3.0)])
	# arcades around the courtyard (east, west, south)
	var arc_d := 5.0
	var court_z0 := zb + hall_d
	var court_len := zf - t - court_z0
	for s: float in [-1.0, 1.0]:
		var axf := Transform3D(Basis(Vector3.UP, -s * PI * 0.5), Vector3(s * (W * 0.5 - t - arc_d * 0.5), 0, court_z0 + court_len * 0.5))
		K.arcade(cm, axf, court_len - arc_d * 2.0, 5.2, arc_d, lod, CREAM)
	for s: float in [-1.0, 1.0]:
		var seg := (W - 2.0 * t - portal_w - 2.0 * arc_d) * 0.5
		var axf2 := Transform3D(Basis(Vector3.UP, PI), Vector3(s * (portal_w * 0.5 + seg * 0.5 + 0.5), 0, zf - t - arc_d * 0.5))
		K.arcade(cm, axf2, seg - 1.0, 5.2, arc_d, lod, CREAM)
	# prayer hall (north) with its courtyard facade of arches
	var hall_h := 11.0
	_solid(cm, col, Vector3(0, hall_h * 0.5 - 0.5, zb + hall_d * 0.5), Vector3(W, hall_h + 1.0, hall_d), WHITE, lod, 0.3, 0.05)
	if lod == 0:
		_merlons(dm, Vector3(-W * 0.5, hall_h, zb + hall_d), Vector3(W * 0.5, hall_h, zb + hall_d), WHITE, 0.7)
		_merlons(dm, Vector3(-W * 0.5, hall_h, zb), Vector3(W * 0.5, hall_h, zb), WHITE, 0.7)
	var hxf := Transform3D(Basis.IDENTITY, Vector3(0, 0, zb + hall_d))
	K.arcade(cm, hxf * Transform3D(Basis.IDENTITY, Vector3(0, 0, 2.5)), W - 2.0 * t - 2.0, 6.5, 5.0, lod, CREAM, 4.2)
	_portal(cm, dm, Transform3D(Basis.IDENTITY, Vector3(0, 0, zb + hall_d + 4.4)), 6.0, 10.0, WHITE, lod, 1.2)
	# domes: great dome on a drum + side domes
	K.dome(cm, Vector3(0, hall_h, zb + hall_d * 0.5), 9.0, K.TILE, lod, 3.2, WHITE, true, 0.12)
	_domes_row(cm, Vector3(-24, hall_h, zb + hall_d * 0.5), Vector3(8, 0, 0), 3, 2.6, K.TILE.lightened(0.05), lod)
	_domes_row(cm, Vector3(8, hall_h, zb + hall_d * 0.5), Vector3(8, 0, 0), 3, 2.6, K.TILE.lightened(0.05), lod)
	# minarets at the front corners + a tall one at the back
	for s: float in [-1.0, 1.0]:
		var mp := Vector3(s * (W * 0.5 + 1.0), 0, zf - 1.0)
		K.minaret(cm, mp, 38.0, lod, WHITE)
		col.box.append([Transform3D(Basis.IDENTITY, mp + Vector3(0, 19, 0)), Vector3(3.6, 38, 3.6)])
	# ablution fountain pavilion (octagonal kiosk on columns with a small dome)
	var fc := Vector3(0, 0, court_z0 + court_len * 0.5 + 2.0)
	K.fountain(cm, fc, 3.2, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, fc + Vector3(0, 0.3, 0)), 3.2, 1.2])
	if lod == 0:
		for k in 8:
			var a := TAU * k / 8.0
			cm.capsule(fc + Vector3(cos(a) * 3.6, 0, sin(a) * 3.6), fc + Vector3(cos(a) * 3.6, 4.2, sin(a) * 3.6), 0.2, 0.18, CREAM, 8, 1)
		cm.lathe(PackedVector2Array([Vector2(4.2, 4.2), Vector2(4.3, 4.7), Vector2(3.6, 4.9)]), CREAM, 16, Transform3D(Basis.IDENTITY, fc), PackedColorArray(), TAU, false, true)
		K.dome(cm, fc + Vector3(0, 4.9, 0), 3.4, K.TILE, lod, 0.0, CREAM, true, 0.25)
		# courtyard trees in planters
		for q: Vector2 in [Vector2(-14, -8), Vector2(14, -8), Vector2(-14, 10), Vector2(14, 10)]:
			var tp := fc + Vector3(q.x, 0, q.y)
			cm.lathe(PackedVector2Array([Vector2(1.3, 0.0), Vector2(1.3, 0.6), Vector2(1.1, 0.65), Vector2(0.0, 0.62)]), K.TILE_DEEP, 12, Transform3D(Basis.IDENTITY, tp))
			K.tree(cm, tp + Vector3(0, 0.6, 0), 4.5, rng, lod, "orange")
	else:
		K.dome(cm, fc + Vector3(0, 4.9, 0), 3.4, K.TILE, lod)

# -----------------------------------------------------------------------------
# Palace of the Caliph (citadel plateau). Local origin = plateau centre.
# -----------------------------------------------------------------------------
static func palace(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 707
	var hw := 100.0
	var hd := 55.0                    # plateau half extents (200 x 110); citadel gate at local (4, hd)
	var wall := Color(0.86, 0.73, 0.57)
	var gx := 4.0
	var corners := [Vector3(-hw, 0, -hd), Vector3(hw, 0, -hd), Vector3(hw, 0, hd), Vector3(-hw, 0, hd)]
	for i in 4:
		var a: Vector3 = corners[i]
		var b: Vector3 = corners[(i + 1) % 4]
		if i == 2:
			var g := Vector3(gx, 0, hd)
			K.wall_segment(cm, a, g + Vector3(9, 0, 0), 6.5, lod, wall)
			K.wall_segment(cm, g - Vector3(9, 0, 0), b, 6.5, lod, wall)
			_wall_col(col, a, g + Vector3(9, 0, 0), 6.5)
			_wall_col(col, g - Vector3(9, 0, 0), b, 6.5)
		else:
			K.wall_segment(cm, a, b, 6.5, lod, wall)
			_wall_col(col, a, b, 6.5)
		K.tower(cm, a, 4.4, 10.5, lod, wall, "dome" if i % 2 == 0 else "crenel")
		col.cyl.append([Transform3D(Basis.IDENTITY, a + Vector3(0, 5, 0)), 4.4, 12.0])
	K.gate(cm, Transform3D(Basis.IDENTITY, Vector3(gx, 0, hd)), lod, wall)
	# --- main palace block (north part) ---
	var pz := -hd + 26.0
	var pw := 64.0
	var pd := 30.0
	var ph := 14.0
	_solid(cm, col, Vector3(0, ph * 0.5 - 0.5, pz), Vector3(pw, ph + 1.0, pd), WHITE, lod, 0.35, 0.05)
	# upper storey galleries
	_solid(cm, col, Vector3(0, ph + 3.0, pz - 2.0), Vector3(pw * 0.6, 6.0, pd * 0.6), CREAM, lod, 0.3, 0.04)
	if lod == 0:
		_merlons(dm, Vector3(-pw * 0.5, ph, pz + pd * 0.5), Vector3(pw * 0.5, ph, pz + pd * 0.5), WHITE, 0.8)
	K.arcade(cm, Transform3D(Basis.IDENTITY, Vector3(-19, ph, pz + pd * 0.5 - 1.6)), 20.0, 4.0, 3.0, lod, CREAM, 2.8)
	K.arcade(cm, Transform3D(Basis.IDENTITY, Vector3(19, ph, pz + pd * 0.5 - 1.6)), 20.0, 4.0, 3.0, lod, CREAM, 2.8)
	# grand iwan facing the garden
	_portal(cm, dm, Transform3D(Basis.IDENTITY, Vector3(0, 0, pz + pd * 0.5 - 0.6)), 9.0, 13.0, WHITE, lod, 3.0)
	# great dome + corner towers with onion domes
	K.dome(cm, Vector3(0, ph + 6.0, pz - 2.0), 10.0, K.TILE, lod, 3.5, WHITE, true, 0.2)
	for sx: float in [-1.0, 1.0]:
		for sz: float in [-1.0, 1.0]:
			var tp := Vector3(sx * (pw * 0.5 - 1.0), 0, pz + sz * (pd * 0.5 - 1.0))
			K.tower(cm, tp, 3.3, ph + 5.0, lod, WHITE, "dome")
			col.cyl.append([Transform3D(Basis.IDENTITY, tp + Vector3(0, (ph + 5.0) * 0.5, 0)), 3.3, ph + 6.0])
	# windows on the garden facade
	if lod == 0:
		for k in 6:
			var u := -27.0 + k * 10.8
			if absf(u) < 8.0:
				continue
			K.window(dm, Transform3D(Basis.IDENTITY, Vector3(u, 2.6, pz + pd * 0.5)), 1.3, 2.6, K.TILE, lod, false)
			K.window(dm, Transform3D(Basis.IDENTITY, Vector3(u, 8.2, pz + pd * 0.5)), 1.1, 2.0, K.TILE, lod, false)
	# --- administrative wings (west / east), arcaded ---
	for s: float in [-1.0, 1.0]:
		var wc := Vector3(s * 70.0, 0, 8.0)
		_solid(cm, col, Vector3(wc.x, 4.5, wc.z), Vector3(18.0, 10.0, 60.0), CREAM, lod, 0.3, 0.04)
		K.arcade(cm, Transform3D(Basis(Vector3.UP, -s * PI * 0.5), Vector3(wc.x - s * 11.5, 0, wc.z)), 56.0, 4.6, 5.0, lod, CREAM)
		_domes_row(cm, Vector3(wc.x, 9.5, wc.z - 18.0), Vector3(0, 0, 18.0), 3, 3.0, K.TILE.darkened(0.05), lod)
	# --- royal garden (chahar bagh) south of the palace ---
	var gz := 18.0
	var gw := 96.0
	var gd := 52.0
	_paving(cm, Vector3(0, 0.05, gz), Vector2(gw, gd), lod, Color(0.82, 0.74, 0.62), 4.0)
	# cross water channels + central pool (water surfaces in det as glossy clay)
	var water := Color(0.2, 0.52, 0.58)
	dm.gloss = 1.0
	dm.cube(Vector3(0, 0.12, gz), Vector3(2.4, 0.06, gd - 4.0), water)
	dm.cube(Vector3(0, 0.12, gz), Vector3(gw - 6.0, 0.06, 2.4), water)
	dm.gloss = 0.0
	for s: float in [-1.0, 1.0]:
		cm.cube(Vector3(s * 1.45, 0.14, gz), Vector3(0.5, 0.28, gd - 4.0), K.STONE)
		cm.cube(Vector3(0, 0.14, gz + s * 1.45), Vector3(gw - 6.0, 0.28, 0.5), K.STONE)
	K.fountain(cm, Vector3(0, 0, gz), 5.0, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, Vector3(0, 0.3, gz)), 5.0, 1.2])
	# four garden quadrants: lawns with trees and flower beds
	for qx: float in [-1.0, 1.0]:
		for qz: float in [-1.0, 1.0]:
			var qc := Vector3(qx * gw * 0.25, 0.0, gz + qz * gd * 0.25)
			cm.cube(qc + Vector3(0, 0.12, 0), Vector3(gw * 0.5 - 6.0, 0.3, gd * 0.5 - 6.0), Color(0.36, 0.56, 0.3))
			if lod == 0:
				for k in 6:
					var tp := qc + Vector3(rng.randf_range(-1, 1) * (gw * 0.25 - 5.0), 0.25, rng.randf_range(-1, 1) * (gd * 0.25 - 5.0))
					_tree(cm, tp, ["cypress", "orange", "palm", "round"][k % 4], rng, lod)
				for k in 8:
					var bp := qc + Vector3(rng.randf_range(-1, 1) * (gw * 0.25 - 4.0), 0.25, rng.randf_range(-1, 1) * (gd * 0.25 - 4.0))
					K.bush(cm, bp, rng.randf_range(0.7, 1.1), rng, lod, true)
	# garden pavilions (kiosks) at the two southern corners of the garden
	for s: float in [-1.0, 1.0]:
		var kc := Vector3(s * 40.0, 0, gz + gd * 0.5 + 3.0)
		kiosk(cm, kc, 4.2, lod)
		col.cyl.append([Transform3D(Basis.IDENTITY, kc + Vector3(0, 0.4, 0)), 5.0, 0.8])

static func kiosk(cm: ClayMesh, kc: Vector3, r: float, lod: int) -> void:
	## Open pavilion: stone platform, ring of columns, cornice and a tiled dome.
	cm.lathe(PackedVector2Array([Vector2(r + 0.8, -0.6), Vector2(r + 0.8, 0.8), Vector2(r + 0.6, 0.85)]), K.STONE, 8, Transform3D(Basis.IDENTITY, kc), PackedColorArray(), TAU, false, true)
	if lod == 0:
		for k in 8:
			var a := TAU * k / 8.0
			cm.capsule(kc + Vector3(cos(a) * r, 0.8, sin(a) * r), kc + Vector3(cos(a) * r, 5.2, sin(a) * r), 0.22, 0.2, WHITE, 8, 1)
	cm.lathe(PackedVector2Array([Vector2(r + 0.7, 5.2), Vector2(r + 0.8, 5.8), Vector2(r + 0.1, 6.0)]), WHITE, 16, Transform3D(Basis.IDENTITY, kc), PackedColorArray(), TAU, false, true)
	K.dome(cm, kc + Vector3(0, 6.0, 0), r, K.TILE, lod, 0.0, WHITE, true, 0.3)

static func _wall_col(col: Dictionary, a: Vector3, b: Vector3, h: float) -> void:
	var dir := b - a
	dir.y = 0.0
	var mid := (a + b) * 0.5
	col.box.append([Transform3D(Basis(Vector3.UP, atan2(dir.x, dir.z)), mid + Vector3(0, h * 0.5 - 0.75, 0)), Vector3(3.2, h + 1.5, dir.length())])

# -----------------------------------------------------------------------------
# Grand Bazaar: market square ringed by shops + covered souk lanes with canopies
# -----------------------------------------------------------------------------
static func bazaar(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	## Open market square ringed by two rows of shops with covered lanes between them.
	var rng := RandomNumberGenerator.new()
	rng.seed = 4242
	var sq := Vector2(44.0, 34.0)
	var ring_d := 9.0
	var lane_w := 5.0
	var gap := 4.0            # half width of the radial lanes
	_paving(cm, Vector3(0, 0.05, 0), sq + Vector2(2.0 * (ring_d + lane_w) + 2.0 * ring_d, 2.0 * (ring_d + lane_w) + 2.0 * ring_d), lod, Color(0.84, 0.75, 0.62), 3.0)
	for ring in 2:
		var inner := sq * 0.5 + Vector2.ONE * (ring * (ring_d + lane_w))
		for side in 4:
			var horizontal := side < 2
			var sgn := -1.0 if side % 2 == 0 else 1.0
			var length := (inner.x * 2.0 + (ring_d * 2.0 if ring == 1 else 0.0)) if horizontal else inner.y * 2.0
			var lots := maxi(2, int(length / 7.0))
			for k in lots:
				var u := -length * 0.5 + (k + 0.5) * length / lots
				if absf(u) < gap + 3.0:
					continue
				var lw := length / lots - 0.1
				var c: Vector3
				var yaw: float
				# ring 0 faces the square, ring 1 faces the lane (inwards as well)
				if horizontal:
					c = Vector3(u, 0, sgn * (inner.y + ring_d * 0.5))
					yaw = PI if sgn < 0.0 else 0.0
				else:
					c = Vector3(sgn * (inner.x + ring_d * 0.5), 0, u)
					yaw = -PI * 0.5 if sgn < 0.0 else PI * 0.5
				var spec := {"w": lw, "d": ring_d, "floors": 2 if rng.randf() < 0.75 else 1, "seed": rng.randi(), "col": K.WALL_COLS[rng.randi() % 8],
					"trim": K.TRIM_COLS[rng.randi() % 7], "exposed": [true, false, ring == 0, false], "shop": true, "awning": true,
					"balcony": 1 if rng.randf() < 0.3 else 0, "roof_props": rng.randf() < 0.5, "beams": rng.randf() < 0.3}
				spec.h = 3.3 * int(spec.floors) + 0.3
				var xf := Transform3D(Basis(Vector3.UP, yaw), c)
				var sv := K.push2(cm, dm, xf)
				K.house(cm, spec, lod, dm)
				K.pop2(cm, dm, sv)
				for b in K.house_collision(spec):
					col.box.append([xf * Transform3D(b[2], b[0]), b[1]])
	# covered lane between the rings: striped canopies
	if lod == 0:
		var mid := sq * 0.5 + Vector2.ONE * (ring_d + lane_w * 0.5)
		for side in 4:
			var horizontal := side < 2
			var sgn := -1.0 if side % 2 == 0 else 1.0
			var length := mid.x * 2.0 if horizontal else mid.y * 2.0
			var n := int(length / 3.4)
			for k in n:
				var u := -length * 0.5 + (k + 0.5) * length / n
				if absf(u) < gap:
					continue
				var c := Vector3(u, 6.9, sgn * mid.y) if horizontal else Vector3(sgn * mid.x, 6.9, u)
				var across := Vector3(0, 0, 1) if horizontal else Vector3(1, 0, 0)
				var along := Vector3(1, 0, 0) if horizontal else Vector3(0, 0, 1)
				var cc: Color = K.CLOTH[(k * 3 + side) % K.CLOTH.size()]
				_canopy(dm, c, across * (lane_w * 0.5 + 0.3), along * 1.3, cc, rng)
	# market stalls on the square
	for st: Array in bazaar_stalls():
		var p: Vector3 = st[0]
		market_stall(cm, dm, Transform3D(Basis(Vector3.UP, float(st[1])), p), int(st[2]), lod, rng)
		col.box.append([Transform3D(Basis.IDENTITY, p + Vector3(0, 0.5, 0)), Vector3(3.0, 1.0, 1.6)])
		if lod == 0 and rng.randf() < 0.6:
			_crates(dm, p + Basis(Vector3.UP, float(st[1])) * Vector3(rng.randf_range(-1.8, 1.8), 0, 1.4), rng)
	K.fountain(cm, Vector3(0, 0, 0), 2.2, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, Vector3(0, 0.3, 0)), 2.2, 1.2])

static func _canopy(dm: ClayMesh, c: Vector3, across: Vector3, along: Vector3, cc: Color, rng: RandomNumberGenerator) -> void:
	## Sagging cloth strip stretched across a lane, with a pale stripe.
	var sag := Vector3(0, -0.55 - rng.randf() * 0.2, 0)
	var a := c - across - along
	var b := c + across - along
	var d := c - across + along
	var e := c + across + along
	var am := (a + b) * 0.5 + sag
	var dm2 := (d + e) * 0.5 + sag
	dm.sway = 0.25
	dm.quad(a, am, dm2, d, cc, true)
	dm.quad(am, b, e, dm2, cc.lightened(0.12), true)
	dm.quad(a.lerp(d, 0.42) + Vector3(0, 0.01, 0), am.lerp(dm2, 0.42) + Vector3(0, 0.01, 0), am.lerp(dm2, 0.58) + Vector3(0, 0.01, 0), a.lerp(d, 0.58) + Vector3(0, 0.01, 0), K.CLOTH[1], true)
	dm.sway = 0.0

static func bazaar_stalls() -> Array:
	## [local position, yaw, goods] of the stalls on the bazaar square (front = local +Z).
	var r := RandomNumberGenerator.new()
	r.seed = 777
	var out := []
	for i in 5:
		for j in 4:
			var p := Vector3(-17.0 + i * 8.5 + r.randf_range(-0.8, 0.8), 0, -12.0 + j * 8.0 + r.randf_range(-0.6, 0.6))
			var yaw := r.randf_range(-0.2, 0.2) + (PI if j % 2 == 0 else 0.0)
			var goods := r.randi() % 5
			if absf(p.x) < 4.5 and absf(p.z) < 4.5:
				continue
			out.append([p, yaw, goods])
	return out

static func market_stall(cm: ClayMesh, dm: ClayMesh, xf: Transform3D, goods: int, lod: int, rng: RandomNumberGenerator) -> void:
	## Wooden stall with a striped awning and goods: 0 pottery, 1 spices, 2 carpets, 3 fruit, 4 fabric.
	var sv := K.push2(cm, dm, xf)
	cm.rounded_box(Vector3(0, 0.45, 0), Vector3(2.8, 0.9, 1.4), 0.06, K.WOOD, 1)
	for sx: float in [-1.35, 1.35]:
		for sz: float in [-0.65, 0.65]:
			cm.capsule(Vector3(sx, 0.0, sz), Vector3(sx, 2.4 if sz < 0.0 else 2.1, sz), 0.05, 0.045, K.WOOD_DARK, 6, 1)
	var ca: Color = K.CLOTH[rng.randi() % K.CLOTH.size()]
	var cb: Color = K.CLOTH[1]
	var n := 6 if lod == 0 else 1
	for k in n:
		var x0 := -1.5 + 3.0 * k / n
		var x1 := -1.5 + 3.0 * (k + 1) / n
		var colr := ca if k % 2 == 0 else cb
		cm.quad(Vector3(x0, 2.45, -0.8), Vector3(x1, 2.45, -0.8), Vector3(x1, 2.1, 0.95), Vector3(x0, 2.1, 0.95), colr, true)
	if lod > 0:
		K.pop2(cm, dm, sv)
		return
	match goods:
		0:
			for k in 5:
				K.jar(dm, Vector3(-1.1 + k * 0.55, 0.9, rng.randf_range(-0.3, 0.3)), rng.randf_range(0.6, 0.9), [Color(0.74, 0.45, 0.3), Color(0.3, 0.52, 0.56), Color(0.85, 0.7, 0.5)][k % 3])
		1:
			for k in 6:
				var sc: Color = [Color(0.85, 0.35, 0.15), Color(0.92, 0.7, 0.2), Color(0.55, 0.3, 0.15), Color(0.75, 0.2, 0.15), Color(0.5, 0.55, 0.25), Color(0.95, 0.85, 0.5)][k]
				var p := Vector3(-1.0 + (k % 3) * 1.0, 0.9, -0.3 + (k / 3) * 0.6)
				dm.lathe(PackedVector2Array([Vector2(0.0, 0.0), Vector2(0.24, 0.0), Vector2(0.26, 0.18), Vector2(0.0, 0.2)]), Color(0.7, 0.55, 0.35), 8, Transform3D(Basis.IDENTITY, p))
				dm.ellipsoid(p + Vector3(0, 0.2, 0), Vector3(0.22, 0.16, 0.22), sc, 8, 5)
		2:
			for k in 3:
				var cc: Color = [Color(0.65, 0.18, 0.15), Color(0.2, 0.3, 0.55), Color(0.75, 0.5, 0.2)][k]
				dm.cube(Vector3(-1.0 + k * 1.0, 0.95, 0), Vector3(0.9, 0.12, 1.2), cc)
				dm.cube(Vector3(-1.0 + k * 1.0, 0.98, 0), Vector3(0.6, 0.02, 0.9), cc.lightened(0.3))
			# hanging carpet at the back
			dm.quad(Vector3(-1.2, 2.3, -0.62), Vector3(1.2, 2.3, -0.62), Vector3(1.2, 0.9, -0.62), Vector3(-1.2, 0.9, -0.62), Color(0.62, 0.15, 0.15), true)
			dm.quad(Vector3(-0.9, 2.1, -0.6), Vector3(0.9, 2.1, -0.6), Vector3(0.9, 1.1, -0.6), Vector3(-0.9, 1.1, -0.6), Color(0.85, 0.65, 0.3), true)
		3:
			for k in 8:
				var fc: Color = [Color(0.95, 0.55, 0.15), Color(0.85, 0.2, 0.2), Color(0.6, 0.75, 0.25), Color(0.95, 0.85, 0.3)][k % 4]
				var p := Vector3(-1.1 + (k % 4) * 0.72, 1.0, -0.3 + (k / 4) * 0.6)
				for m in 3:
					dm.sphere(p + Vector3(rng.randf_range(-0.15, 0.15), m * 0.08, rng.randf_range(-0.12, 0.12)), 0.1, fc, 6, 4)
		_:
			for k in 4:
				var cc: Color = K.CLOTH[(k + 2) % K.CLOTH.size()]
				dm.rounded_box(Vector3(-1.0 + k * 0.66, 1.05, 0), Vector3(0.55, 0.3, 1.0), 0.08, cc, 1)
	K.pop2(cm, dm, sv)

# -----------------------------------------------------------------------------
# House of Knowledge: library + madrasa around an arcaded courtyard, observatory
# -----------------------------------------------------------------------------
static func library(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 3131
	var W := 56.0
	var Dd := 64.0
	var h := 10.0
	var t := 7.0          # wing depth
	var colr := Color(0.92, 0.84, 0.72)
	# four wings around the courtyard (entrance in the west wing facing the street -X)
	var wings := [[Vector3(0, h * 0.5 - 0.5, -Dd * 0.5 + t * 0.5), Vector3(W, h + 1.0, t)], [Vector3(0, h * 0.5 - 0.5, Dd * 0.5 - t * 0.5), Vector3(W, h + 1.0, t)],
		[Vector3(W * 0.5 - t * 0.5, h * 0.5 - 0.5, 0), Vector3(t, h + 1.0, Dd - 2.0 * t)]]
	for w in wings:
		_solid(cm, col, w[0], w[1], colr, lod, 0.3, 0.04)
	# west wing split by the portal
	for s: float in [-1.0, 1.0]:
		var seg := (Dd - 2.0 * t - 10.0) * 0.5
		_solid(cm, col, Vector3(-W * 0.5 + t * 0.5, h * 0.5 - 0.5, s * (5.0 + seg * 0.5)), Vector3(t, h + 1.0, seg), colr, lod, 0.3, 0.04)
	_portal(cm, dm, Transform3D(Basis(Vector3.UP, -PI * 0.5), Vector3(-W * 0.5 + 0.8, 0, 0)), 5.0, 8.0, colr, lod, 2.0)
	col.box.append([Transform3D(Basis.IDENTITY, Vector3(-W * 0.5 + t * 0.5, h + 0.5, 0)), Vector3(t, 3.0, 10.0)])
	# courtyard: paving, two-storey arcades, central fountain, orange trees
	var cw := W - 2.0 * t
	var cd := Dd - 2.0 * t
	_paving(cm, Vector3(0, 0.05, 0), Vector2(cw, cd), lod, PAVING, 2.5)
	for s: float in [-1.0, 1.0]:
		K.arcade(cm, Transform3D(Basis(Vector3.UP, PI if s > 0.0 else 0.0), Vector3(0, 0, s * (cd * 0.5 - 1.8))), cw - 1.0, 4.5, 3.5, lod, colr)
		K.arcade(cm, Transform3D(Basis(Vector3.UP, PI if s > 0.0 else 0.0), Vector3(0, 4.7, s * (cd * 0.5 - 1.8))), cw - 1.0, 4.0, 3.5, lod, colr.lightened(0.03))
	K.fountain(cm, Vector3(0, 0, 0), 2.6, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, Vector3(0, 0.3, 0)), 2.6, 1.2])
	for q: Vector2 in [Vector2(-9, -12), Vector2(9, -12), Vector2(-9, 12), Vector2(9, 12)]:
		_tree(cm, Vector3(q.x, 0.0, q.y), "orange", rng, lod)
	# domed reading hall (east wing) + smaller domes
	K.dome(cm, Vector3(W * 0.5 - t * 0.5, h, 0), 6.0, K.TILE, lod, 2.5, colr, true, 0.1)
	_domes_row(cm, Vector3(-W * 0.5 + t * 0.5, h, -18.0), Vector3(0, 0, 36.0), 2, 2.6, K.TILE.lightened(0.05), lod)
	# observatory tower at the north-east corner (astronomy)
	var op := Vector3(W * 0.5 + 4.0, 0, -Dd * 0.5 + 4.0)
	K.tower(cm, op, 4.0, 20.0, lod, colr, "dome")
	col.cyl.append([Transform3D(Basis.IDENTITY, op + Vector3(0, 10.0, 0)), 4.0, 21.0])
	if lod == 0:
		# armillary sphere on a plinth in the courtyard
		var ap := Vector3(0, 0, -cd * 0.5 + 6.0)
		dm.rounded_box(ap + Vector3(0, 0.5, 0), Vector3(1.0, 1.0, 1.0), 0.1, K.STONE, 1)
		dm.gloss = 0.7
		for k in 3:
			dm.torus(ap + Vector3(0, 1.9, 0), 0.7, 0.04, K.GOLD, 18, 4, Basis(Vector3.RIGHT, PI * 0.5) * Basis(Vector3.FORWARD, k * PI / 3.0))
		dm.gloss = 0.0
		# windows on the street facades
		for k in 5:
			var u := -24.0 + k * 12.0
			K.window(dm, Transform3D(Basis(Vector3.UP, PI), Vector3(u, 4.0, -Dd * 0.5)), 1.0, 2.0, K.TILE, lod)
			K.window(dm, Transform3D(Basis.IDENTITY, Vector3(u, 4.0, Dd * 0.5)), 1.0, 2.0, K.TILE, lod)

# -----------------------------------------------------------------------------
# Guard barracks: L-shaped quarters, training yard, stables, watchtower
# -----------------------------------------------------------------------------
static func barracks(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 919
	var colr := Color(0.82, 0.66, 0.5)
	# quarters along the north and west sides
	_solid(cm, col, Vector3(-6, 3.8, -38), Vector3(84, 8.6, 12), colr, lod, 0.3, 0.05)
	_solid(cm, col, Vector3(-44, 3.8, 2), Vector3(12, 8.6, 68), colr, lod, 0.3, 0.05)
	K.arcade(cm, Transform3D(Basis.IDENTITY, Vector3(-2, 0, -29.5)), 70.0, 4.2, 5.0, lod, colr.lightened(0.04))
	K.arcade(cm, Transform3D(Basis(Vector3.UP, PI * 0.5), Vector3(-35.5, 0, 4)), 56.0, 4.2, 5.0, lod, colr.lightened(0.04))
	if lod == 0:
		_merlons(dm, Vector3(-48, 8.1, -44), Vector3(36, 8.1, -44), colr, 0.7)
		for k in 8:
			K.window(dm, Transform3D(Basis.IDENTITY, Vector3(-38 + k * 10.0, 5.6, -32)), 0.8, 1.3, K.TRIM_COLS[3], lod)
	# training yard (packed sand) with dummies, racks, targets
	cm.cube(Vector3(4, 0.06, 4), Vector3(60, 0.12, 50), Color(0.86, 0.74, 0.56))
	if lod == 0:
		for k in 6:
			training_dummy(dm, Vector3(-14 + k * 6.0, 0, -6), rng)
		for k in 3:
			weapon_rack(dm, Vector3(-20 + k * 10.0, 0, -24), lod)
		for k in 3:
			var tp := Vector3(30, 0, -14 + k * 10.0)
			archery_target(dm, Transform3D(Basis(Vector3.UP, -PI * 0.5), tp))
		# sparring ring (rope circle)
		dm.torus(Vector3(6, 0.9, 16), 7.0, 0.05, Color(0.75, 0.65, 0.45), 32, 3)
		for k in 8:
			var a := TAU * k / 8.0
			dm.capsule(Vector3(6 + cos(a) * 7.0, 0, 16 + sin(a) * 7.0), Vector3(6 + cos(a) * 7.0, 1.0, 16 + sin(a) * 7.0), 0.07, 0.06, K.WOOD, 6, 1)
	# stables (south side): long roofed building open to the yard
	var sc := Vector3(10, 0, 40)
	_solid(cm, col, sc + Vector3(0, 2.8, 2.5), Vector3(56, 5.6, 6), colr, lod, 0.25, 0.04)
	cm.cube(sc + Vector3(0, 4.6, -1.5), Vector3(56, 0.3, 4.5), K.WOOD, Basis(Vector3.RIGHT, -0.12))
	if lod == 0:
		for k in 15:
			var x := -26.0 + k * 3.7
			dm.capsule(sc + Vector3(x, 0, -3.6), sc + Vector3(x, 4.3, -3.6), 0.09, 0.08, K.WOOD_DARK, 6, 1)
			dm.cube(sc + Vector3(x + 1.85, 0.6, -0.5), Vector3(0.1, 1.2, 4.0), K.WOOD)
		for k in 4:
			dm.cube(sc + Vector3(-20 + k * 13.0, 0.35, -2.5), Vector3(2.0, 0.6, 0.7), K.WOOD.darkened(0.1))
	# watchtower
	var wt := Vector3(40, 0, -40)
	K.tower(cm, wt, 3.2, 16.0, lod, colr)
	col.cyl.append([Transform3D(Basis.IDENTITY, wt + Vector3(0, 8, 0)), 3.2, 17.0])

static func training_dummy(dm: ClayMesh, p: Vector3, rng: RandomNumberGenerator) -> void:
	dm.capsule(p, p + Vector3(0, 1.9, 0), 0.07, 0.06, K.WOOD, 6, 1)
	dm.capsule(p + Vector3(-0.55, 1.45, 0), p + Vector3(0.55, 1.45, 0), 0.06, 0.06, K.WOOD, 6, 1)
	dm.ellipsoid(p + Vector3(0, 1.25, 0), Vector3(0.3, 0.45, 0.24), Color(0.85, 0.75, 0.5), 10, 6)
	dm.sphere(p + Vector3(0, 1.95, 0), 0.18, Color(0.85, 0.75, 0.5), 8, 5)
	dm.cube(p + Vector3(0, 0.05, 0), Vector3(0.6, 0.1, 0.6), K.WOOD_DARK, Basis(Vector3.UP, rng.randf()))

static func weapon_rack(dm: ClayMesh, p: Vector3, lod: int) -> void:
	dm.cube(p + Vector3(0, 1.0, 0), Vector3(2.4, 0.08, 0.1), K.WOOD)
	dm.cube(p + Vector3(0, 0.3, 0), Vector3(2.4, 0.08, 0.1), K.WOOD)
	for s: float in [-1.15, 1.15]:
		dm.cube(p + Vector3(s, 0.7, 0), Vector3(0.1, 1.4, 0.3), K.WOOD_DARK)
	for k in 5:
		var x := -0.9 + k * 0.45
		dm.capsule(p + Vector3(x, 0.1, 0.05), p + Vector3(x, 1.7 + (k % 2) * 0.3, 0.05), 0.025, 0.02, Color(0.75, 0.76, 0.78) if k % 2 == 0 else K.WOOD, 4, 1)

static func archery_target(dm: ClayMesh, xf: Transform3D) -> void:
	var old := dm.push(xf)
	for s: float in [-0.5, 0.5]:
		dm.capsule(Vector3(s, 0, -0.3), Vector3(s * 0.6, 1.9, 0.05), 0.05, 0.05, K.WOOD, 6, 1)
	var cols := [Color(0.9, 0.88, 0.8), Color(0.2, 0.35, 0.6), Color(0.8, 0.2, 0.2), Color(0.95, 0.8, 0.3)]
	for k in 4:
		dm.lathe(PackedVector2Array([Vector2(0.75 - k * 0.18, 0.0), Vector2(0.75 - k * 0.18, 0.08 + k * 0.01), Vector2(0.0, 0.08 + k * 0.01)]), cols[k], 18, Transform3D(Basis(Vector3.RIGHT, PI * 0.5), Vector3(0, 1.3, 0.05)))
	dm.pop(old)

# -----------------------------------------------------------------------------
# Garden of the Falls (around the plunge pool). Local origin = pool area centre.
# -----------------------------------------------------------------------------
static func falls_garden(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, origin: Vector3) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 5150
	var pool := Vector2(WorldDef.RIVER[WorldDef.FALLS_LIP + 1][0], WorldDef.RIVER[WorldDef.FALLS_LIP + 1][1])
	var pl := Vector3(pool.x - origin.x, 0, pool.y - origin.z)
	# stone rim around the pool: east and west arcs (open to the waterfall and the canal)
	for arc: Vector2 in [Vector2(-0.33, 0.33), Vector2(0.67, 1.33)]:
		var segs := 7
		for k in segs:
			var a0 := PI * lerpf(arc.x, arc.y, float(k) / segs)
			var a1 := PI * lerpf(arc.x, arc.y, float(k + 1) / segs)
			var p0 := pl + Vector3(cos(a0), 0, sin(a0)) * 13.0
			var p1 := pl + Vector3(cos(a1), 0, sin(a1)) * 13.0
			p0.y = maxf(Terrain.height(p0.x + origin.x, p0.z + origin.z) - origin.y, -1.5)
			p1.y = maxf(Terrain.height(p1.x + origin.x, p1.z + origin.z) - origin.y, -1.5)
			var mid := (p0 + p1) * 0.5
			var dir := p1 - p0
			var b := Basis(Vector3.UP, atan2(dir.x, dir.z))
			cm.rounded_box(mid + Vector3(0, 0.3, 0), Vector3(0.8, 1.0, dir.length() + 0.3), 0.15, K.STONE, 1, b)
			col.box.append([Transform3D(b, mid + Vector3(0, 0.3, 0)), Vector3(0.8, 1.0, dir.length() + 0.3)])
	# pavilion overlooking the pool (west side)
	var kc := pl + Vector3(-24, 0, 4)
	kc.y = Terrain.height(kc.x + origin.x, kc.z + origin.z) - origin.y
	kiosk(cm, kc, 3.4, lod)
	col.cyl.append([Transform3D(Basis.IDENTITY, kc + Vector3(0, -0.1, 0)), 4.2, 1.6])
	# terraces of palms, cypresses and flowering bushes on the slopes
	for k in 26:
		var a := rng.randf() * TAU
		var r := rng.randf_range(16.0, 44.0)
		var p := pl + Vector3(cos(a) * r, 0, sin(a) * r)
		var w := Vector2(p.x + origin.x, p.z + origin.z)
		if float(WorldDef.river_info(w)[0]) < WorldDef.RIVER_WIDTH * 0.5 + 3.0:
			continue
		p.y = Terrain.height(w.x, w.y) - origin.y
		var kinds := ["palm", "palm", "cypress", "round", "orange"]
		if lod == 0 or k % 3 == 0:
			_tree(cm, p, kinds[k % kinds.size()], rng, lod)
		if lod == 0:
			K.bush(dm, p + Vector3(1.6, 0, 0.8), rng.randf_range(0.7, 1.1), rng, lod, true)

# -----------------------------------------------------------------------------
# Bridge over the canal (spec: a, b = deck end points (world), w = width)
# -----------------------------------------------------------------------------
static func bridge(cm: ClayMesh, dm: ClayMesh, lod: int, col: Dictionary, spec: Dictionary) -> void:
	## Local frame: origin at the bridge centre, span along local Z.
	var length: float = spec.length
	var w: float = spec.w
	var rise := 1.2
	var n := 8 if lod == 0 else 4
	# deck as a gentle arc of slabs
	for k in n:
		var t0 := float(k) / n
		var t1 := float(k + 1) / n
		var z0 := lerpf(-length * 0.5, length * 0.5, t0)
		var z1 := lerpf(-length * 0.5, length * 0.5, t1)
		var y0 := rise * sin(PI * t0)
		var y1 := rise * sin(PI * t1)
		var mid := Vector3(0, (y0 + y1) * 0.5 - 0.25, (z0 + z1) * 0.5)
		var ang := atan2(y1 - y0, z1 - z0)
		var b := Basis(Vector3.RIGHT, -ang)
		var seg := Vector3(w, 0.5, (z1 - z0) / cos(ang) + 0.05)
		cm.cube(mid, seg, K.STONE.darkened(0.03), b)
		col.box.append([Transform3D(b, mid), seg])
		if lod == 0:
			for s: float in [-1.0, 1.0]:
				cm.rounded_box(mid + Vector3(s * (w * 0.5 - 0.2), 0.55, 0), Vector3(0.35, 0.7, seg.z), 0.1, K.STONE, 1, b)
	# arch below (pointed) as a thick extruded spandrel band
	var span := length * 0.62
	var arch_h := 3.2
	var poly := PackedVector2Array([Vector2(-length * 0.5, 0.0), Vector2(-length * 0.5, -3.0)])
	var arch := K.arch_poly(span, arch_h, 0.2, 8 if lod == 0 else 4)
	var pts := []
	for pt in arch:
		if pt.y > 0.001:
			pts.append(Vector2(pt.x, pt.y - arch_h - 0.6))
	pts.sort_custom(func(p1: Vector2, p2: Vector2) -> bool: return p1.x < p2.x)
	poly.append(Vector2(-span * 0.5, -3.0))
	for pt in pts:
		poly.append(pt)
	poly.append(Vector2(span * 0.5, -3.0))
	poly.append(Vector2(length * 0.5, -3.0))
	poly.append(Vector2(length * 0.5, 0.0))
	poly.append(Vector2(0.0, rise - 0.4))
	cm.extrude(poly, w - 0.2, K.STONE.darkened(0.08), Transform3D(Basis(Vector3.UP, PI * 0.5), Vector3.ZERO), 0.1 if lod == 0 else 0.0, true)

static func _crates(dm: ClayMesh, p: Vector3, rng: RandomNumberGenerator) -> void:
	var n := rng.randi_range(1, 3)
	for k in n:
		var s := rng.randf_range(0.45, 0.65)
		var q := p + Vector3(k * 0.62 - 0.6, s * 0.5, rng.randf_range(-0.1, 0.1))
		dm.rounded_box(q, Vector3(s, s, s), 0.03, K.WOOD.lightened(0.08), 1, Basis(Vector3.UP, rng.randf_range(-0.3, 0.3)))
	if rng.randf() < 0.5:
		K.jar(dm, p + Vector3(1.2, 0, 0.1), 1.0, Color(0.74, 0.45, 0.3))
