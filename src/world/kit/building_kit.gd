class_name BuildingKit
extends RefCounted
## Procedural clay architecture: courtyard-city houses (arched doors, framed
## windows, mashrabiya balconies, protruding beams, parapets, roof clutter,
## stairs), city walls, towers, gates, domes, minarets, arcades.
## Every builder appends to a ClayMesh in the caller's local frame; lod 0 = full
## detail, lod 1 = silhouettes + big openings only (distant chunks).

const WALL_COLS := [
	Color(0.9, 0.74, 0.55), Color(0.88, 0.63, 0.42), Color(0.94, 0.88, 0.76), Color(0.9, 0.69, 0.57),
	Color(0.96, 0.93, 0.86), Color(0.83, 0.57, 0.41), Color(0.92, 0.8, 0.6), Color(0.86, 0.67, 0.5),
]
const TRIM_COLS := [
	Color(0.24, 0.55, 0.58), Color(0.22, 0.37, 0.6), Color(0.3, 0.5, 0.36), Color(0.47, 0.3, 0.18),
	Color(0.62, 0.27, 0.22), Color(0.2, 0.47, 0.55), Color(0.78, 0.6, 0.3),
]
const WOOD := Color(0.46, 0.3, 0.18)
const WOOD_DARK := Color(0.3, 0.19, 0.12)
const OPENING := Color(0.13, 0.09, 0.08)
const TILE := Color(0.18, 0.56, 0.6)
const TILE_DEEP := Color(0.12, 0.42, 0.5)
const GOLD := Color(0.96, 0.76, 0.3)
const STONE := Color(0.83, 0.77, 0.67)
const CLOTH := [Color(0.82, 0.25, 0.2), Color(0.95, 0.93, 0.86), Color(0.9, 0.62, 0.2), Color(0.25, 0.45, 0.65), Color(0.3, 0.55, 0.4), Color(0.62, 0.3, 0.5)]

# -----------------------------------------------------------------------------
# helpers
# -----------------------------------------------------------------------------
static func arch_poly(w: float, h: float, pointed := 0.3, seg := 6) -> PackedVector2Array:
	## Two-centred (pointed) arch outline, x centred, y from 0 to h, counter-clockwise.
	var r := w * 0.5
	var e := r * pointed
	var rr := r + e
	var apex := sqrt(rr * rr - e * e)
	var spring := maxf(h - apex, 0.0)
	var ta := acos(e / rr)
	var pts := PackedVector2Array([Vector2(-r, 0), Vector2(r, 0)])
	for k in seg + 1:
		var th := ta * float(k) / seg
		pts.append(Vector2(-e + rr * cos(th), spring + rr * sin(th)))
	for k in range(seg - 1, -1, -1):
		var th := ta * float(k) / seg
		pts.append(Vector2(e - rr * cos(th), spring + rr * sin(th)))
	return pts

static func arch_band(w: float, h: float, band: float, pointed := 0.3, seg := 6) -> PackedVector2Array:
	## Horseshoe-shaped frame around an arched opening of size w x h (open at the bottom).
	var o := arch_poly(w + band * 2.0, h + band, pointed, seg)
	var i := arch_poly(w, h, pointed, seg)
	var pts := PackedVector2Array()
	for k in range(1, o.size()):
		pts.append(o[k])
	pts.append(o[0])
	pts.append(i[0])
	for k in range(i.size() - 1, 1, -1):
		pts.append(i[k])
	pts.append(i[1])
	return pts

static func crescent(cm: ClayMesh, c: Vector3, r: float, thick: float, yaw := 0.0) -> void:
	## Upright crescent (finial), horns pointing up, in the plane facing +Z (rotated by yaw).
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	var n := 9
	var b := Basis(Vector3.UP, yaw)
	for k in n + 1:
		var t := float(k) / n
		var a := lerpf(0.5, TAU - 0.5, t) + PI * 0.5
		var rr := r * (1.0 - 0.18 * sin(t * PI))
		pts.append(c + b * Vector3(cos(a) * rr, sin(a) * rr + 0.2 * r, 0))
		rad.append(thick * (0.15 + 0.85 * sin(t * PI)))
	cm.tube(pts, rad, GOLD, 6, false, false, 0.7)

static func push2(cm: ClayMesh, dm: ClayMesh, xf: Transform3D) -> Array:
	## Push a frame on the body and the detail mesh. At LOD > 0 they are the same
	## mesh, which must only be pushed once.
	var a := cm.push(xf)
	var b := dm.push(xf) if dm != cm else a
	return [a, b]

static func pop2(cm: ClayMesh, dm: ClayMesh, saved: Array) -> void:
	cm.pop(saved[0])
	if dm != cm:
		dm.pop(saved[1])

static func face_xf(face: int, u: float, y: float, w: float, d: float, out := 0.0) -> Transform3D:
	## Frame on a facade of a w x d footprint: origin on the wall surface (pushed `out`
	## metres outward), local +Z = outward normal, local +Y = up, u = offset along the wall.
	match face:
		0:
			return Transform3D(Basis(Vector3.UP, PI), Vector3(-u, y, -d * 0.5 - out))
		1:
			return Transform3D(Basis(Vector3.UP, PI * 0.5), Vector3(w * 0.5 + out, y, -u))
		2:
			return Transform3D(Basis.IDENTITY, Vector3(u, y, d * 0.5 + out))
		_:
			return Transform3D(Basis(Vector3.UP, -PI * 0.5), Vector3(-w * 0.5 - out, y, u))

static func face_len(face: int, w: float, d: float) -> float:
	return w if face % 2 == 0 else d

static func opening(cm: ClayMesh, xf: Transform3D, w: float, h: float, frame_col: Color, inner_col := OPENING, pointed := 0.3, frame := 0.14, lod := 0) -> void:
	## Arched opening on a wall: coloured frame + dark recess (+ sill).
	var seg := 4 if lod == 0 else 3
	if frame > 0.0 and lod == 0:
		cm.extrude(arch_band(w, h, frame, pointed, seg), 0.16, frame_col, xf * Transform3D(Basis.IDENTITY, Vector3(0, 0, 0.08)), 0.0, false)
	cm.extrude(arch_poly(w, h, pointed, seg), 0.08, inner_col, xf * Transform3D(Basis.IDENTITY, Vector3(0, 0, 0.04)), 0.0, false)

static func door(cm: ClayMesh, xf: Transform3D, w: float, h: float, trim: Color, painted: bool, lod: int) -> void:
	opening(cm, xf, w, h, trim, OPENING, 0.35, 0.18, lod)
	if lod == 0:
		# wooden leaves (two panels) slightly inside the frame + step
		var leaf_col := trim.darkened(0.25) if painted else WOOD
		cm.extrude(arch_poly(w * 0.94, h * 0.97, 0.35, 5), 0.1, leaf_col, xf * Transform3D(Basis.IDENTITY, Vector3(0, 0.0, 0.05)), 0.015, false)
		cm.cube(xf * Vector3(0, h * 0.4, 0.105), Vector3(0.04, h * 0.78, 0.02), leaf_col.darkened(0.4), xf.basis)
		for s: float in [-1.0, 1.0]:
			cm.sphere(xf * Vector3(s * 0.12, h * 0.45, 0.12), 0.035, GOLD, 6, 4)
		cm.rounded_box(xf * Vector3(0, 0.08, 0.35), Vector3(w + 0.5, 0.18, 0.55), 0.06, STONE.darkened(0.05), 1, xf.basis)

static func window(cm: ClayMesh, xf: Transform3D, w: float, h: float, trim: Color, lod: int, shutters := false) -> void:
	opening(cm, xf, w, h, trim, OPENING, 0.35, 0.1, lod)
	if lod == 0:
		cm.cube(xf * Vector3(0, -0.04, 0.12), Vector3(w + 0.3, 0.08, 0.2), trim.lightened(0.1), xf.basis)
		if shutters:
			for s: float in [-1.0, 1.0]:
				cm.cube(xf * Vector3(s * (w * 0.5 + 0.2), h * 0.42, 0.1), Vector3(0.36, h * 0.8, 0.05), trim, xf.basis)

static func mashrabiya(cm: ClayMesh, xf: Transform3D, w: float, h: float, lod: int) -> void:
	## Projecting wooden lattice balcony; xf origin at the wall surface, floor level.
	var dep := 0.65
	if lod > 0:
		cm.cube(xf * Vector3(0, h * 0.5, dep * 0.5), Vector3(w, h, dep), WOOD, xf.basis)
		return
	cm.rounded_box(xf * Vector3(0, h * 0.5, dep * 0.5), Vector3(w, h, dep), 0.05, WOOD, 1, xf.basis)
	# lattice: darker recessed bands with light slats
	cm.cube(xf * Vector3(0, h * 0.55, dep + 0.005), Vector3(w * 0.84, h * 0.6, 0.02), WOOD_DARK, xf.basis)
	var n := maxi(3, int(w / 0.22))
	for k in n:
		var x := -w * 0.42 + (float(k) + 0.5) * (w * 0.84 / n)
		cm.cube(xf * Vector3(x, h * 0.55, dep + 0.02), Vector3(0.035, h * 0.6, 0.03), WOOD.lightened(0.15), xf.basis)
	for yy: float in [0.38, 0.55, 0.72]:
		cm.cube(xf * Vector3(0, h * yy, dep + 0.03), Vector3(w * 0.84, 0.035, 0.03), WOOD.lightened(0.15), xf.basis)
	# cap + corbels
	cm.rounded_box(xf * Vector3(0, h + 0.06, dep * 0.5 + 0.05), Vector3(w + 0.2, 0.14, dep + 0.2), 0.05, WOOD_DARK, 1, xf.basis)
	for s: float in [-1.0, 1.0]:
		cm.rounded_box(xf * Vector3(s * (w * 0.5 - 0.12), -0.18, dep * 0.4), Vector3(0.14, 0.36, dep * 0.8), 0.04, WOOD_DARK, 1, xf.basis)

static func beams(cm: ClayMesh, xf: Transform3D, length: float, y: float) -> void:
	## Row of protruding wooden roof beams (vigas) along a wall.
	var n := int(length / 0.95)
	for k in n:
		var x := -length * 0.5 + (float(k) + 0.5) * (length / n)
		cm.capsule(xf * Vector3(x, y, -0.05), xf * Vector3(x, y, 0.32), 0.075, 0.07, WOOD, 6, 2)

static func dome(cm: ClayMesh, c: Vector3, r: float, col: Color, lod: int, drum_h := 0.0, drum_col := Color.WHITE, finial := true, onion := 0.0) -> void:
	## Dome on an optional drum; onion > 0 bulges the profile (Persian / Mughal look).
	var seg := 20 if lod == 0 else 10
	if drum_h > 0.0:
		var prof := PackedVector2Array([Vector2(r * 1.04, 0.0), Vector2(r * 1.04, drum_h), Vector2(r * 1.1, drum_h), Vector2(r * 1.1, drum_h + 0.15 * r)])
		cm.lathe(prof, drum_col, seg, Transform3D(Basis.IDENTITY, c))
		if lod == 0:
			# drum windows
			var nw := 8
			for k in nw:
				var a := TAU * float(k) / nw
				var dir := Vector3(sin(a), 0, cos(a))
				var wxf := Transform3D(Basis(Vector3.UP, a), c + dir * r * 1.03 + Vector3(0, drum_h * 0.22, 0))
				cm.extrude(arch_poly(r * 0.28, drum_h * 0.6, 0.3, 4), 0.06, OPENING, wxf, 0.0, false)
		c.y += drum_h + 0.15 * r
	var prof2 := PackedVector2Array()
	var steps := 9 if lod == 0 else 5
	for k in steps + 1:
		var t := float(k) / steps
		var ang := t * PI * 0.5
		var rad := r * cos(ang) * (1.0 + onion * sin(ang * 2.0) * 0.5)
		var hy := r * sin(ang) * (1.0 + onion * 0.45)
		prof2.append(Vector2(maxf(rad, 0.0), hy))
	prof2[prof2.size() - 1].x = 0.0
	var save_gloss := cm.gloss
	cm.gloss = 0.35
	cm.lathe(prof2, col, seg, Transform3D(Basis.IDENTITY, c))
	cm.gloss = save_gloss
	if finial and lod == 0:
		var top := c + Vector3(0, r * (1.0 + onion * 0.45), 0)
		cm.gloss = 0.6
		cm.capsule(top, top + Vector3(0, r * 0.32, 0), r * 0.045, r * 0.03, GOLD, 8, 2)
		cm.sphere(top + Vector3(0, r * 0.18, 0), r * 0.07, GOLD, 8, 5)
		crescent(cm, top + Vector3(0, r * 0.46, 0), r * 0.1, r * 0.03)
		cm.gloss = save_gloss

static func parapet(cm: ClayMesh, w: float, d: float, y: float, col: Color, crenel: bool, lod: int, t := 0.28, ph := 0.55) -> void:
	var sides := [[Vector3(0, 0, -d * 0.5 + t * 0.5), Vector3(w, ph, t)], [Vector3(0, 0, d * 0.5 - t * 0.5), Vector3(w, ph, t)],
		[Vector3(-w * 0.5 + t * 0.5, 0, 0), Vector3(t, ph, d - t * 2.0)], [Vector3(w * 0.5 - t * 0.5, 0, 0), Vector3(t, ph, d - t * 2.0)]]
	for s in sides:
		var c: Vector3 = s[0]
		var sz: Vector3 = s[1]
		if lod == 0:
			cm.rounded_box(c + Vector3(0, y + ph * 0.5, 0), sz, 0.08, col, 1)
		else:
			cm.cube(c + Vector3(0, y + ph * 0.5, 0), sz, col)
	if crenel and lod == 0:
		# stepped merlons
		for s in sides:
			var c: Vector3 = s[0]
			var sz: Vector3 = s[1]
			var along := sz.x > sz.z
			var length := sz.x if along else sz.z
			var n := int(length / 1.1)
			for k in n:
				var o := -length * 0.5 + (float(k) + 0.5) * (length / n)
				var mc := c + (Vector3(o, 0, 0) if along else Vector3(0, 0, o)) + Vector3(0, y + ph + 0.22, 0)
				cm.rounded_box(mc, Vector3(0.55 if along else t, 0.45, t if along else 0.55), 0.1, col, 1)

static func jar(cm: ClayMesh, p: Vector3, s: float, col: Color) -> void:
	var prof := PackedVector2Array([Vector2(0, 0), Vector2(0.14, 0.0), Vector2(0.22, 0.12), Vector2(0.24, 0.3), Vector2(0.16, 0.48), Vector2(0.09, 0.55), Vector2(0.11, 0.6), Vector2(0.0, 0.6)])
	for i in prof.size():
		prof[i] *= s
	cm.lathe(prof, col, 10, Transform3D(Basis.IDENTITY, p))

static func plant_pot(cm: ClayMesh, p: Vector3, s: float, rng: RandomNumberGenerator) -> void:
	var pot := Color(0.75, 0.42, 0.28).lerp(Color(0.25, 0.5, 0.55), 1.0 if rng.randf() < 0.3 else 0.0)
	var prof := PackedVector2Array([Vector2(0, 0), Vector2(0.16, 0), Vector2(0.22, 0.3), Vector2(0.25, 0.34), Vector2(0.0, 0.34)])
	for i in prof.size():
		prof[i] *= s
	cm.lathe(prof, pot, 10, Transform3D(Basis.IDENTITY, p))
	var green := Color(0.32, 0.55, 0.28).lerp(Color(0.45, 0.62, 0.3), rng.randf())
	cm.ellipsoid(p + Vector3(0, 0.45 * s, 0), Vector3(0.32, 0.26, 0.32) * s, green, 10, 6)
	if rng.randf() < 0.5:
		var fl := [Color(0.9, 0.3, 0.4), Color(0.95, 0.8, 0.3), Color(0.9, 0.5, 0.7)][rng.randi() % 3] as Color
		for k in 3:
			var a := rng.randf() * TAU
			cm.sphere(p + Vector3(cos(a) * 0.2 * s, 0.6 * s, sin(a) * 0.2 * s), 0.06 * s, fl, 6, 4)

static func awning(cm: ClayMesh, xf: Transform3D, w: float, depth: float, y: float, col_a: Color, col_b: Color, lod: int, poles := true) -> void:
	## Sloped striped cloth awning attached to a wall (xf: wall frame, +Z outward).
	var stripes := maxi(2, int(w / 0.45)) if lod == 0 else 1
	var sag := 0.08
	for k in stripes:
		var x0 := -w * 0.5 + w * float(k) / stripes
		var x1 := -w * 0.5 + w * float(k + 1) / stripes
		var col := col_a if k % 2 == 0 else col_b
		if lod > 0:
			col = col_a.lerp(col_b, 0.5)
		var a := xf * Vector3(x0, y, 0.05)
		var b := xf * Vector3(x1, y, 0.05)
		var c := xf * Vector3(x1, y - 0.55, depth)
		var d := xf * Vector3(x0, y - 0.55, depth)
		var m1 := (a + d) * 0.5 + Vector3(0, -sag, 0)
		var m2 := (b + c) * 0.5 + Vector3(0, -sag, 0)
		cm.quad(a, b, m2, m1, col, true)
		cm.quad(m1, m2, c, d, col, true)
		if lod == 0:
			# scalloped valance
			cm.quad(d, c, c + Vector3(0, -0.2, 0), d + Vector3(0, -0.2, 0), col, true)
	if poles and lod == 0:
		for s: float in [-1.0, 1.0]:
			var top := xf * Vector3(s * w * 0.48, y - 0.55, depth)
			var bot := xf * Vector3(s * w * 0.48, 0.0, depth)
			cm.capsule(bot, top, 0.04, 0.035, WOOD, 6, 1)

static func stairs(cm: ClayMesh, xf: Transform3D, length: float, rise: float, width: float, col: Color, lod: int) -> void:
	## Straight exterior stair against a wall (xf frame: +Z outward from wall, x along wall).
	var n := maxi(4, int(rise / 0.3))
	if lod > 0:
		n = maxi(2, n / 3)
	for k in n:
		var t0 := float(k) / n
		var x := -length * 0.5 + length * (t0 + 0.5 / n)
		var hy := rise * float(k + 1) / n
		cm.cube(xf * Vector3(x, hy * 0.5, width * 0.5), Vector3(length / n + 0.02, hy, width), col if k % 2 == 0 else col.darkened(0.04), xf.basis)

# -----------------------------------------------------------------------------
# House
# -----------------------------------------------------------------------------
static func flat_opening(cm: ClayMesh, xf: Transform3D, w: float, h: float, col := OPENING) -> void:
	## LOD1 opening: a single dark arched face slightly off the wall.
	var poly := arch_poly(w, h, 0.3, 3)
	var tris := Geometry2D.triangulate_polygon(poly)
	if tris.is_empty():
		poly.reverse()
		tris = Geometry2D.triangulate_polygon(poly)
	cm._flat_face(poly, tris, 0.06, Vector3(0, 0, 1), col, xf)

static func house(cm: ClayMesh, spec: Dictionary, lod: int, dm: ClayMesh = null) -> void:
	## Courtyard-city house. cm receives the shadow-casting body, dm (optional) the
	## small details (openings, balconies, beams, roof clutter).
	## spec: w, d, h, floors, seed, col, trim, exposed[4], balcony, beams, crenel, dome,
	##       upper, stairs_face, awning, shop, roof_props, painted_door
	if dm == null:
		dm = cm
	var w: float = spec.w
	var d: float = spec.d
	var h: float = spec.h
	var rng := RandomNumberGenerator.new()
	rng.seed = int(spec.seed)
	var col: Color = spec.col
	var trim: Color = spec.trim
	var floors: int = spec.get("floors", maxi(1, int(h / 3.2)))
	var exposed: Array = spec.get("exposed", [true, true, true, true])
	var base_y := -0.8
	if lod >= 2:
		# far silhouette: one box (parapet folded in) + dome
		cm.cube(Vector3(0, (h + 0.5 + base_y) * 0.5, 0), Vector3(w, h + 0.5 - base_y, d), col)
		if spec.get("upper", false):
			var ub2 := upper_box(spec)
			cm.cube(ub2[0], ub2[1], col.lightened(0.03))
		if spec.get("dome", false):
			var r2 := RandomNumberGenerator.new()
			r2.seed = int(spec.seed)
			var dxz := Vector2(r2.randf_range(-0.2, 0.2) * w, r2.randf_range(0.0, 0.25) * d)
			dome(cm, Vector3(dxz.x, h, dxz.y), minf(w, d) * 0.26, TILE, 1)
		return
	# --- body ---
	if lod == 0:
		cm.wobble = 0.045
		cm.wobble_freq = 0.33
		cm.rounded_box(Vector3(0, (h + base_y) * 0.5, 0), Vector3(w, h - base_y, d), 0.3, col, 2, Basis.IDENTITY, 0.01)
		cm.wobble = 0.0
		cm.rounded_box(Vector3(0, 0.2, 0), Vector3(w + 0.12, 0.8, d + 0.12), 0.12, col.darkened(0.1), 1)
		cm.cube(Vector3(0, h - 0.03, 0), Vector3(w - 0.45, 0.06, d - 0.45), col.darkened(0.12))
	else:
		cm.cube(Vector3(0, (h + base_y) * 0.5, 0), Vector3(w, h - base_y, d), col)
	parapet(cm, w - 0.05, d - 0.05, h - 0.05, col.lightened(0.04), spec.get("crenel", false), lod)
	# --- rooftop volumes ---
	var dome_xz := Vector2(rng.randf_range(-0.2, 0.2) * w, rng.randf_range(0.0, 0.25) * d)
	if spec.get("upper", false):
		var ub := upper_box(spec)
		var uc: Vector3 = ub[0]
		var uw: float = ub[1].x
		var uh: float = ub[1].y
		var ud: float = ub[1].z
		dome_xz = Vector2(-signf(uc.x) * w * 0.22, -d * 0.2)
		if lod == 0:
			cm.wobble = 0.035
			cm.rounded_box(uc, Vector3(uw, uh, ud), 0.25, col.lightened(0.03), 1)
			cm.wobble = 0.0
		else:
			cm.cube(uc, Vector3(uw, uh, ud), col.lightened(0.03))
		var old := cm.push(Transform3D(Basis.IDENTITY, Vector3(uc.x, h, uc.z)))
		parapet(cm, uw, ud, uh - 0.05, col.lightened(0.05), false, lod, 0.22, 0.4)
		cm.pop(old)
		if lod == 0:
			var oldd := dm.push(Transform3D(Basis.IDENTITY, Vector3(uc.x, h, uc.z)))
			window(dm, face_xf(0, 0.0, 0.9, uw, ud), 0.7, 1.2, trim, lod)
			if absf(uc.z) > 0.01:
				door(dm, face_xf(0 if uc.z > 0.0 else 2, 0.0, 0.0, uw, ud), 1.0, 2.0, trim, false, lod)
			dm.pop(oldd)
	if spec.get("dome", false):
		var dr := minf(w, d) * 0.26
		var dcol: Color = TILE if rng.randf() < 0.55 else col.lightened(0.08)
		dome(cm, Vector3(dome_xz.x, h, dome_xz.y), dr, dcol, lod, 0.6, col.lightened(0.05), lod == 0 and rng.randf() < 0.5)
	# --- facades ---
	var front: int = spec.get("front", 0)
	var shop: bool = spec.get("shop", false)
	for face in 4:
		if not exposed[face]:
			continue
		var flen := face_len(face, w, d)
		if lod > 0:
			if face == front:
				flat_opening(cm, face_xf(face, 0.0, 0.0, w, d), 1.6 if shop else 1.2, 2.3)
				if floors >= 2:
					flat_opening(cm, face_xf(face, -flen * 0.25, 4.2, w, d), 0.7, 1.1)
					flat_opening(cm, face_xf(face, flen * 0.25, 4.2, w, d), 0.7, 1.1)
			continue
		if face == front:
			var dx := rng.randf_range(-0.25, 0.25) * maxf(flen - 3.0, 0.0)
			if shop:
				# wide shop arch with a counter; door to the side
				opening(dm, face_xf(face, dx, 0.0, w, d), minf(3.0, flen - 1.6), 2.6, trim, OPENING, 0.25, 0.18, lod)
				dm.rounded_box(face_xf(face, dx, 0.0, w, d) * Vector3(0, 0.45, 0.35), Vector3(minf(3.0, flen - 1.6), 0.9, 0.6), 0.08, WOOD, 1, face_xf(face, dx, 0.0, w, d).basis)
			else:
				door(dm, face_xf(face, dx, 0.0, w, d), 1.3, 2.3, trim, spec.get("painted_door", false), lod)
			if spec.get("awning", false):
				var ac: Color = CLOTH[rng.randi() % CLOTH.size()]
				awning(cm, face_xf(face, dx, 0.0, w, d), minf(flen * 0.8, 4.0), 1.7, 3.0, ac, CLOTH[1], lod)
			var has_balc: bool = spec.get("balcony", 0) > 0 and floors >= 2
			for f in range(1, floors):
				var nwin := clampi(int(flen / 3.0), 1, 3)
				for k in nwin:
					var u := -flen * 0.5 + (float(k) + 0.5) * flen / nwin
					if has_balc and f == 1 and absf(u - dx) < 1.4:
						continue
					window(dm, face_xf(face, u, 3.3 * f + 0.9, w, d), 0.7, 1.15, trim, lod, rng.randf() < 0.3)
			if has_balc:
				mashrabiya(dm, face_xf(face, dx, 3.5, w, d), minf(2.0, flen * 0.4), 1.8, lod)
			elif floors == 1 and not shop and flen > 4.0:
				var wu := dx + (1.7 if dx < 0.0 else -1.7)
				window(dm, face_xf(face, wu, 1.0, w, d), 0.6, 0.9, trim, lod)
			_door_dressing(cm, dm, face_xf(face, dx, 0.0, w, d), flen, dx, h, shop, rng)
		else:
			var nw := clampi(int(flen / 3.6), 0, 3)
			for f in floors:
				for k in nw:
					if rng.randf() < 0.4:
						continue
					var u := -flen * 0.5 + (float(k) + 0.5) * flen / nw
					window(dm, face_xf(face, u, 3.3 * f + 1.0, w, d), 0.6, 1.0, trim, lod)
		if spec.get("beams", false) and (face == front or face == (front + 2) % 4):
			var oldb := dm.push(face_xf(face, 0.0, 0.0, w, d))
			beams(dm, Transform3D.IDENTITY, flen - 0.6, h - 0.5)
			dm.pop(oldb)
	# --- exterior stair ---
	if spec.has("stairs_face"):
		var sf: int = spec.stairs_face
		var sl := face_len(sf, w, d)
		stairs(cm, face_xf(sf, 0.0, 0.0, w, d), minf(sl - 0.6, h * 1.1), h - 0.1, 1.1, col.darkened(0.06), lod)
	# --- roof clutter ---
	if lod == 0 and spec.get("roof_props", false):
		var ry := h
		for k in rng.randi_range(1, 3):
			var p := Vector3(rng.randf_range(-0.33, 0.33) * w, ry, rng.randf_range(-0.33, 0.33) * d)
			if rng.randf() < 0.5:
				jar(dm, p, rng.randf_range(0.9, 1.3), Color(0.72, 0.45, 0.3).lerp(Color(0.85, 0.7, 0.55), rng.randf()))
			else:
				plant_pot(dm, p, rng.randf_range(0.9, 1.4), rng)
		if rng.randf() < 0.35:
			laundry(dm, Vector3(-w * 0.3, ry, rng.randf_range(-0.3, 0.3) * d), Vector3(w * 0.3, ry, rng.randf_range(-0.3, 0.3) * d), rng)

static func _door_dressing(cm: ClayMesh, dm: ClayMesh, xf: Transform3D, flen: float, dx: float, h: float, shop: bool, rng: RandomNumberGenerator) -> void:
	## Lived-in touches around the entrance: pots, a wall lantern, climbing bougainvillea.
	var side := 1.0 if rng.randf() < 0.5 else -1.0
	var room_r := flen * 0.5 - dx * side - 1.0      # free wall length on that side of the door
	if rng.randf() < 0.6 and room_r > 0.6:
		plant_pot(dm, xf * Vector3(side * 1.05, 0.0, 0.45), rng.randf_range(0.9, 1.2), rng)
		if rng.randf() < 0.4 and room_r > 1.3:
			jar(dm, xf * Vector3(side * 1.6, 0.0, 0.4), rng.randf_range(0.9, 1.2), Color(0.74, 0.45, 0.3).lerp(TILE, 0.35 if rng.randf() < 0.3 else 0.0))
	if rng.randf() < 0.5:
		# wall lantern on a bracket (glows at night)
		var lp := Vector3(-side * 1.15, 2.55, 0.0)
		var iron := Color(0.22, 0.18, 0.15)
		dm.capsule(xf * (lp + Vector3(0, 0.25, 0.02)), xf * (lp + Vector3(0, 0.25, 0.32)), 0.025, 0.025, iron, 4, 1)
		dm.cube(xf * (lp + Vector3(0, 0.15, 0.32)), Vector3(0.2, 0.05, 0.2), iron, xf.basis)
		dm.glow = 1.0
		dm.ellipsoid(xf * (lp + Vector3(0, -0.02, 0.32)), Vector3(0.09, 0.14, 0.09), Color(1.0, 0.8, 0.45), 6, 4)
		dm.glow = 0.0
	if rng.randf() < 0.28 and room_r > 0.8 and not shop:
		# climbing vine with flowers over the door corner
		var vine := Color(0.3, 0.5, 0.26)
		var fl := [Color(0.88, 0.25, 0.55), Color(0.92, 0.45, 0.65), Color(0.95, 0.85, 0.35)][rng.randi() % 3] as Color
		dm.sway = 0.25
		var top := minf(h - 0.4, rng.randf_range(2.8, 4.2))
		var steps := 5
		for k in steps:
			var t := float(k) / (steps - 1)
			var p := Vector3(side * (1.0 + 0.4 * sin(t * 3.0)), t * top + 0.4, 0.12)
			var r := lerpf(0.32, 0.5, sin(t * PI))
			dm.ellipsoid(xf * p, Vector3(r, r * 0.85, 0.2), vine.lerp(vine.lightened(0.15), rng.randf()), 7, 4, xf.basis)
			for m in 2:
				var q := p + Vector3(rng.randf_range(-0.3, 0.3), rng.randf_range(-0.2, 0.25), 0.18)
				dm.sphere(xf * q, 0.07, fl, 5, 3)
		# arch over the door top
		for k in 4:
			var t := float(k) / 3.0
			var p := Vector3(lerpf(side * 0.9, -side * 0.4, t), top - 0.2 + sin(t * PI) * 0.2, 0.14)
			dm.ellipsoid(xf * p, Vector3(0.36, 0.28, 0.2), vine.lightened(0.05), 7, 4, xf.basis)
			dm.sphere(xf * (p + Vector3(0.1, -0.1, 0.17)), 0.07, fl, 5, 3)
		dm.sway = 0.0

static func laundry(dm: ClayMesh, a: Vector3, b: Vector3, rng: RandomNumberGenerator) -> void:
	dm.capsule(a, a + Vector3(0, 1.6, 0), 0.04, 0.035, WOOD, 6, 1)
	dm.capsule(b, b + Vector3(0, 1.6, 0), 0.04, 0.035, WOOD, 6, 1)
	dm.tube(PackedVector3Array([a + Vector3(0, 1.55, 0), (a + b) * 0.5 + Vector3(0, 1.4, 0), b + Vector3(0, 1.55, 0)]), PackedFloat32Array([0.012, 0.012, 0.012]), Color(0.9, 0.88, 0.8), 4, false, false)
	var along := (b - a).normalized()
	dm.sway = 0.35
	for k in 3:
		var t := (float(k) + 0.6) / 3.6
		var p := a.lerp(b, t) + Vector3(0, 1.45 - 0.12 * sin(t * PI), 0)
		var cc: Color = CLOTH[rng.randi() % CLOTH.size()]
		var ww := rng.randf_range(0.35, 0.6)
		dm.quad(p - along * ww * 0.5, p + along * ww * 0.5, p + along * ww * 0.5 + Vector3(0, -0.7, 0), p - along * ww * 0.5 + Vector3(0, -0.7, 0), cc, true)
	dm.sway = 0.0

static func house_collision(spec: Dictionary) -> Array:
	## [[center, size, basis]] boxes in house-local space (body + roof parapet-less top + stair ramp).
	var w: float = spec.w
	var d: float = spec.d
	var h: float = spec.h
	var out := [[Vector3(0, (h - 0.8) * 0.5, 0), Vector3(w, h + 0.8, d), Basis.IDENTITY]]
	if spec.has("stairs_face"):
		var sf: int = spec.stairs_face
		var sl := face_len(sf, w, d)
		var length := minf(sl - 0.6, h * 1.1)
		var xf := face_xf(sf, 0.0, 0.0, w, d)
		var ang := atan2(h - 0.1, length)
		var ramp_len := sqrt(length * length + h * h)
		var c := xf * Vector3(0, (h - 0.1) * 0.5 - 0.15, 0.55)
		var b := xf.basis * Basis(Vector3(0, 0, 1), ang)
		out.append([c, Vector3(ramp_len, 0.3, 1.1), b])
	if spec.get("upper", false):
		var ub := upper_box(spec)
		out.append([ub[0], ub[1], Basis.IDENTITY])
	return out

static func upper_box(spec: Dictionary) -> Array:
	## Rooftop setback room: [centre, size] in house-local space.
	var w: float = spec.w
	var d: float = spec.d
	var h: float = spec.h
	var r := RandomNumberGenerator.new()
	r.seed = int(spec.seed) + 17
	var uw := w * r.randf_range(0.42, 0.55)
	var ud := d * r.randf_range(0.42, 0.55)
	var uh := 3.0
	var uc := Vector3((w - uw) * 0.5 - 0.3, h + uh * 0.5, (d - ud) * 0.5 - 0.3)
	if r.randf() < 0.5:
		uc.x = -uc.x
	return [uc, Vector3(uw, uh, ud)]

# -----------------------------------------------------------------------------
# Fortifications
# -----------------------------------------------------------------------------
static func wall_segment(cm: ClayMesh, a: Vector3, b: Vector3, h: float, lod: int, col := Color(0.86, 0.72, 0.55)) -> void:
	## City wall from a to b (ground points), thickness 3.2 m, walkway + merlons on top.
	var dir := b - a
	dir.y = 0.0
	var length := dir.length()
	if length < 0.5:
		return
	var yaw := atan2(dir.x, dir.z)
	var basis := Basis(Vector3.UP, yaw)
	var mid := (a + b) * 0.5
	var base_y := minf(a.y, b.y) - 1.5
	var top := maxf(a.y, b.y) + h
	var th := 3.2
	if lod == 0:
		cm.wobble = 0.06
		cm.wobble_freq = 0.25
		cm.rounded_box(Vector3(mid.x, (base_y + top) * 0.5, mid.z), Vector3(th, top - base_y, length + 0.4), 0.3, col, 1, basis, 0.03)
		cm.wobble = 0.0
		# string course
		cm.rounded_box(Vector3(mid.x, top - 0.9, mid.z), Vector3(th + 0.25, 0.3, length + 0.4), 0.1, col.darkened(0.08), 1, basis)
		var n := int(length / 1.6)
		for k in n:
			var t := (float(k) + 0.5) / n - 0.5
			for s: float in [-1.0, 1.0]:
				var p := Vector3(mid.x, top + 0.55, mid.z) + basis * Vector3(s * (th * 0.5 - 0.25), 0, t * length)
				cm.rounded_box(p, Vector3(0.45, 1.1, 0.85), 0.12, col.lightened(0.03), 1, basis)
	else:
		cm.cube(Vector3(mid.x, (base_y + top) * 0.5, mid.z), Vector3(th, top - base_y, length + 0.4), col, basis)

static func tower(cm: ClayMesh, p: Vector3, r: float, h: float, lod: int, col := Color(0.86, 0.72, 0.55), cap := "crenel") -> void:
	var seg := 16 if lod == 0 else 8
	var prof := PackedVector2Array([Vector2(r * 1.08, -2.0), Vector2(r, h * 0.15), Vector2(r * 0.96, h), Vector2(r * 1.1, h), Vector2(r * 1.1, h + 0.5), Vector2(r * 0.9, h + 0.5)])
	if lod == 0:
		cm.wobble = 0.06
		cm.wobble_freq = 0.3
	cm.lathe(prof, col, seg, Transform3D(Basis.IDENTITY, p), PackedColorArray(), TAU, false, true)
	cm.wobble = 0.0
	if lod == 0:
		if cap == "crenel":
			var n := int(TAU * r / 1.5)
			for k in n:
				var a := TAU * float(k) / n
				cm.rounded_box(p + Vector3(sin(a) * r * 1.0, h + 1.0, cos(a) * r * 1.0), Vector3(0.7, 1.0, 0.45), 0.12, col.lightened(0.03), 1, Basis(Vector3.UP, a))
		elif cap == "dome":
			dome(cm, p + Vector3(0, h + 0.5, 0), r * 0.9, TILE, lod)
		# arrow slits
		for k in 4:
			var a := TAU * float(k) / 4.0 + 0.4
			var xf := Transform3D(Basis(Vector3.UP, a), p + Vector3(sin(a), 0, cos(a)) * r * 0.97 + Vector3(0, h * 0.6, 0))
			cm.extrude(arch_poly(0.35, 1.4, 0.3, 3), 0.1, OPENING, xf, 0.0, false)

static func gate(cm: ClayMesh, xf: Transform3D, lod: int, col := Color(0.86, 0.72, 0.55)) -> void:
	## Gatehouse: two flanking towers and a pointed arch passage along local Z (open).
	var w := 7.0      # passage width
	var h := 9.0      # arch height
	var depth := 9.0
	var total_h := 15.0
	var old := cm.push(xf)
	# arch facade halves (front and back), polygon with the arch cut out
	var half_w := w * 0.5
	var outer := 7.5
	var arch := arch_poly(w, h, 0.32, 8)
	for side: float in [-1.0, 1.0]:
		var poly := PackedVector2Array()
		poly.append(Vector2(side * half_w, 0))
		poly.append(Vector2(side * outer, 0))
		poly.append(Vector2(side * outer, total_h))
		poly.append(Vector2(0, total_h))
		# arch points from apex down to the springing on this side
		var pts := []
		for pt in arch:
			if pt.y > 0.0 and (pt.x * side >= -0.001):
				pts.append(pt)
		pts.sort_custom(func(p1: Vector2, p2: Vector2) -> bool: return p1.y > p2.y)
		for pt in pts:
			poly.append(pt)
		cm.extrude(poly, depth, col, Transform3D.IDENTITY, 0.15 if lod == 0 else 0.0, true)
	# frame around the arch (glazed tile band) and wooden doors open inward
	if lod == 0:
		for zs: float in [1.0, -1.0]:
			var fxf := Transform3D(Basis(Vector3.UP, 0.0 if zs > 0.0 else PI), Vector3(0, 0, zs * (depth * 0.5 + 0.1)))
			cm.extrude(arch_band(w, h, 0.55, 0.32, 8), 0.2, TILE, fxf, 0.05, false)
			cm.extrude(arch_band(w + 1.1, h + 0.55, 0.3, 0.32, 8), 0.16, col.lightened(0.06), fxf, 0.04, false)
		for s: float in [-1.0, 1.0]:
			cm.rounded_box(Vector3(s * (half_w - 0.3), 3.4, depth * 0.5 - 1.6), Vector3(0.25, 6.8, 3.2), 0.05, WOOD, 1, Basis(Vector3.UP, s * 0.2))
	# flanking towers
	for s: float in [-1.0, 1.0]:
		tower(cm, Vector3(s * 8.5, 0, 0), 3.6, 17.0, lod, col)
	# crenellations on top of the gate block
	if lod == 0:
		for k in 7:
			var x := -outer + 1.0 + k * (outer * 2.0 - 2.0) / 6.0
			for z: float in [-depth * 0.5 + 0.3, depth * 0.5 - 0.3]:
				cm.rounded_box(Vector3(x, total_h + 0.6, z), Vector3(0.8, 1.2, 0.5), 0.12, col.lightened(0.03), 1)
	cm.pop(old)

# -----------------------------------------------------------------------------
# Religious & civic landmarks
# -----------------------------------------------------------------------------
static func minaret(cm: ClayMesh, p: Vector3, h: float, lod: int, col := Color(0.95, 0.92, 0.85), accent := TILE) -> void:
	var seg := 14 if lod == 0 else 8
	# square base
	if lod == 0:
		cm.rounded_box(p + Vector3(0, 3.5, 0), Vector3(3.6, 7.0, 3.6), 0.15, col, 1)
	else:
		cm.cube(p + Vector3(0, 3.5, 0), Vector3(3.6, 7.0, 3.6), col)
	var shaft := PackedVector2Array([Vector2(1.45, 7.0), Vector2(1.3, h * 0.62), Vector2(1.55, h * 0.62), Vector2(1.55, h * 0.62 + 0.4), Vector2(1.15, h * 0.62 + 0.4), Vector2(1.05, h * 0.86), Vector2(1.35, h * 0.86), Vector2(1.35, h * 0.86 + 0.35), Vector2(0.95, h * 0.86 + 0.35), Vector2(0.95, h)])
	var cols := PackedColorArray()
	for i in shaft.size():
		cols.append(col if i < 2 or (i > 4 and i < 6) or i > 8 else accent)
	cm.lathe(shaft, col, seg, Transform3D(Basis.IDENTITY, p), cols)
	if lod == 0:
		# balcony railings
		for yb: float in [h * 0.62 + 0.4, h * 0.86 + 0.35]:
			cm.torus(p + Vector3(0, yb + 0.45, 0), 1.45, 0.06, WOOD_DARK, 16, 4)
		# window slits
		for k in 4:
			var a := TAU * k / 4.0
			var wxf := Transform3D(Basis(Vector3.UP, a), p + Vector3(sin(a), 0, cos(a)) * 1.36 + Vector3(0, h * 0.4, 0))
			cm.extrude(arch_poly(0.4, 1.2, 0.35, 3), 0.08, OPENING, wxf, 0.0, false)
	dome(cm, p + Vector3(0, h, 0), 1.0, accent, lod, 0.0, col, true, 0.35)

static func arcade(cm: ClayMesh, xf: Transform3D, length: float, h: float, depth: float, lod: int, col: Color, bay := 3.2) -> void:
	## Arcade (riwaq): row of pointed arches along local X, facing +Z, roofed.
	var old := cm.push(xf)
	var n := maxi(1, int(length / bay))
	var bw := length / n
	var pier := 0.55
	var opening_w := bw - pier
	# front facade = row of halves between arches
	for k in n + 1:
		var x := -length * 0.5 + k * bw
		if lod == 0:
			cm.rounded_box(Vector3(x, h * 0.5, depth * 0.5 - 0.3), Vector3(pier, h, 0.6), 0.08, col, 1)
		else:
			cm.cube(Vector3(x, h * 0.5, depth * 0.5 - 0.3), Vector3(pier, h, 0.6), col)
	for k in n:
		var x := -length * 0.5 + (k + 0.5) * bw
		# spandrel above each arch: polygon = rectangle minus arch
		var arch := arch_poly(opening_w, h * 0.72, 0.3, 5 if lod == 0 else 3)
		for side: float in [-1.0, 1.0]:
			var poly := PackedVector2Array([Vector2(0, h), Vector2(side * opening_w * 0.5, h)])
			var pts := []
			for pt in arch:
				if pt.y > 0.01 and pt.x * side >= -0.001:
					pts.append(pt)
			pts.sort_custom(func(p1: Vector2, p2: Vector2) -> bool: return p1.y < p2.y)
			for pt in pts:
				poly.append(pt)
			if poly.size() >= 3:
				cm.extrude(poly, 0.6, col, Transform3D(Basis.IDENTITY, Vector3(x, 0, depth * 0.5 - 0.3)), 0.0, true)
		if lod == 0:
			cm.extrude(arch_band(opening_w, h * 0.72, 0.16, 0.3, 5), 0.1, col.darkened(0.06), Transform3D(Basis.IDENTITY, Vector3(x, 0.0, depth * 0.5 + 0.05)), 0.03, false)
	# back wall + roof
	cm.cube(Vector3(0, h * 0.5, -depth * 0.5 + 0.3), Vector3(length, h, 0.6), col.darkened(0.08))
	cm.cube(Vector3(0, h + 0.2, 0), Vector3(length + 0.3, 0.4, depth + 0.2), col.lightened(0.04))
	cm.cube(Vector3(0, 0.05, 0), Vector3(length, 0.1, depth), STONE)
	cm.pop(old)

static func fountain(cm: ClayMesh, p: Vector3, r: float, lod: int) -> void:
	## Octagonal tiled basin with a central column (water surface added separately).
	var prof := PackedVector2Array([Vector2(r, 0), Vector2(r, 0.55), Vector2(r - 0.25, 0.6), Vector2(r - 0.3, 0.2), Vector2(0, 0.2)])
	var cols := PackedColorArray([STONE, STONE, STONE.lightened(0.05), TILE, TILE])
	cm.lathe(prof, STONE, 8, Transform3D(Basis.IDENTITY, p), cols)
	if lod == 0:
		var col_prof := PackedVector2Array([Vector2(0.22, 0.2), Vector2(0.18, 1.2), Vector2(0.55, 1.3), Vector2(0.6, 1.4), Vector2(0.2, 1.45), Vector2(0.15, 1.9), Vector2(0.0, 2.0)])
		cm.lathe(col_prof, STONE.lightened(0.05), 10, Transform3D(Basis.IDENTITY, p))
		cm.sphere(p + Vector3(0, 1.4, 0), 0.08, TILE, 6, 4)

static func palm(cm: ClayMesh, p: Vector3, h: float, rng: RandomNumberGenerator, lod: int) -> void:
	## Date palm: curved ringed trunk, drooping fronds, date clusters.
	var lean := Vector3(rng.randf_range(-1, 1), 0, rng.randf_range(-1, 1)).normalized() * h * rng.randf_range(0.05, 0.16)
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	var cols := PackedColorArray()
	var nseg := 6 if lod == 0 else 3
	var trunk := Color(0.55, 0.42, 0.3)
	for k in nseg + 1:
		var t := float(k) / nseg
		pts.append(p + Vector3(0, h * t, 0) + lean * t * t)
		rad.append(lerpf(0.26, 0.17, t))
		cols.append(trunk.darkened(0.12) if k % 2 == 0 else trunk)
	cm.tube(pts, rad, trunk, 6 if lod == 0 else 4, false, lod == 0, 1.0, cols)
	var top := p + Vector3(0, h, 0) + lean
	var nf := 8 if lod == 0 else 6
	var green := Color(0.3, 0.55, 0.26)
	cm.sway = 0.6
	for k in nf:
		var a := TAU * float(k) / nf + rng.randf() * 0.3
		var dir := Vector3(cos(a), rng.randf_range(0.25, 0.6), sin(a))
		cm.leaf(top, dir, rng.randf_range(2.3, 3.1) * h / 7.0 + 0.6, 0.55, 0.42, green.lerp(Color(0.42, 0.62, 0.3), rng.randf()), Color(0.55, 0.65, 0.32), 4 if lod == 0 else 2, 0.25, Vector3.ZERO, 4 if lod == 0 else 3, lod == 0)
	cm.sway = 0.0
	if lod == 0:
		cm.sphere(top, 0.32, trunk.darkened(0.1), 6, 4)
		for k in 2:
			var a := rng.randf() * TAU
			cm.ellipsoid(top + Vector3(cos(a) * 0.35, -0.5, sin(a) * 0.35), Vector3(0.2, 0.32, 0.2), Color(0.8, 0.5, 0.2), 6, 4)

static func tree(cm: ClayMesh, p: Vector3, h: float, rng: RandomNumberGenerator, lod: int, kind := "round") -> void:
	var trunk := Color(0.5, 0.38, 0.28)
	match kind:
		"cypress":
			cm.capsule(p, p + Vector3(0, h * 0.2, 0), 0.15, 0.12, trunk, 6, 1)
			cm.sway = 0.25
			cm.ellipsoid(p + Vector3(0, h * 0.55, 0), Vector3(0.75, h * 0.48, 0.75) * rng.randf_range(0.9, 1.1), Color(0.2, 0.4, 0.24), 10 if lod == 0 else 6, 7 if lod == 0 else 4)
			cm.sway = 0.0
		"olive", "orange", "round":
			var leaf_col := Color(0.32, 0.52, 0.27)
			if kind == "olive":
				leaf_col = Color(0.5, 0.58, 0.4)
			cm.capsule(p, p + Vector3(0, h * 0.45, 0), 0.2, 0.14, trunk, 6, 1)
			cm.sway = 0.35
			var nb := 4 if lod == 0 else 1
			for k in nb:
				var o := Vector3(rng.randf_range(-1, 1), rng.randf_range(-0.2, 0.4), rng.randf_range(-1, 1)) * h * 0.18
				if nb == 1:
					o = Vector3.ZERO
				cm.ellipsoid(p + Vector3(0, h * 0.68, 0) + o, Vector3(h * 0.3, h * 0.24, h * 0.3) * rng.randf_range(0.8, 1.05), leaf_col.lerp(leaf_col.lightened(0.15), rng.randf()), 10 if lod == 0 else 7, 6 if lod == 0 else 4)
			cm.sway = 0.0
			if kind == "orange" and lod == 0:
				for k in 7:
					var a := rng.randf() * TAU
					var y := rng.randf_range(0.5, 0.85) * h
					cm.sphere(p + Vector3(cos(a) * h * 0.3, y, sin(a) * h * 0.3), 0.09, Color(0.95, 0.55, 0.15), 6, 4)

static func bush(cm: ClayMesh, p: Vector3, s: float, rng: RandomNumberGenerator, lod: int, flowers := false) -> void:
	var g := Color(0.33, 0.55, 0.28).lerp(Color(0.48, 0.62, 0.32), rng.randf())
	cm.sway = 0.3
	cm.ellipsoid(p + Vector3(0, s * 0.35, 0), Vector3(s * 0.6, s * 0.45, s * 0.6), g, 9 if lod == 0 else 6, 5 if lod == 0 else 3)
	cm.sway = 0.0
	if flowers and lod == 0:
		var fl := [Color(0.92, 0.3, 0.45), Color(0.95, 0.82, 0.3), Color(0.95, 0.55, 0.75), Color(0.85, 0.35, 0.2)][rng.randi() % 4] as Color
		for k in 6:
			var a := rng.randf() * TAU
			cm.sphere(p + Vector3(cos(a) * s * 0.45, s * (0.5 + rng.randf() * 0.3), sin(a) * s * 0.45), 0.07 * s + 0.03, fl, 6, 4)

static func rock(cm: ClayMesh, p: Vector3, s: float, rng: RandomNumberGenerator, lod: int, col := Color(0.66, 0.55, 0.46)) -> void:
	cm.wobble = 0.18 * s if lod == 0 else 0.0
	cm.wobble_freq = 0.8 / s
	cm.ellipsoid(p + Vector3(0, s * 0.2, 0), Vector3(s, s * rng.randf_range(0.5, 0.85), s * rng.randf_range(0.7, 1.1)), col.lerp(col.lightened(0.12), rng.randf()), 10 if lod == 0 else 6, 6 if lod == 0 else 4, Basis(Vector3.UP, rng.randf() * TAU))
	cm.wobble = 0.0
