class_name ClayMesh
extends RefCounted
## Procedural soft-clay mesh builder.
##
## Generates rounded, organic geometry (rounded boxes, ellipsoids, tapered
## capsules, lathes, swept tubes, extrusions) with:
##   * vertex colours (RGB albedo, A = baked ambient occlusion)
##   * subtle hand-made "wobble" displacement with matching normal perturbation
##   * per-vertex material parameters packed in UV/UV2:
##       static meshes : UV  = (gloss, glow)   UV2 = (sway, unused)
##       skinned meshes: UV  = (rest.x, rest.y) UV2 = (rest.z, gloss)
##   * optional bone indices/weights for skinned characters and animals.
##
## Godot front faces are clockwise; all primitives here emit clockwise triangles
## when seen from outside.

static var _noise: FastNoiseLite

var verts := PackedVector3Array()
var norms := PackedVector3Array()
var cols := PackedColorArray()
var uv1 := PackedVector2Array()
var uv2 := PackedVector2Array()
var bones := PackedInt32Array()
var weights := PackedFloat32Array()
var idx := PackedInt32Array()

var skinned := false
## Store rest-space position in UV/UV2 (for moving meshes: characters, weapons, animals).
var rest_uv := false
## Current transform applied to every primitive added.
var xf := Transform3D.IDENTITY
## Hand-made irregularity (metres) and its spatial frequency (1/m).
var wobble := 0.0
var wobble_freq := 1.6
## Ground contact AO: surfaces within `ground_ao` metres above `ao_floor_y` darken.
var ground_ao := 0.0
var ao_floor_y := 0.0
## Darken downward-facing surfaces (sky occlusion approximation).
var down_ao := 0.22
## Material params for following primitives.
var gloss := 0.0
var glow := 0.0
var sway := 0.0
## Skinning: rigid bone or custom weight function func(pos: Vector3) -> Array[PackedInt32Array, PackedFloat32Array]
var bone := 0
var weight_fn: Callable
## Extra AO multiplier for following primitives (e.g. recessed parts).
var ao_mul := 1.0

func _init(p_skinned := false, p_rest_uv := false) -> void:
	skinned = p_skinned
	rest_uv = p_skinned or p_rest_uv
	if _noise == null:
		_noise = FastNoiseLite.new()
		_noise.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
		_noise.frequency = 1.0
		_noise.seed = 1337

func vertex_count() -> int:
	return verts.size()

func tri_count() -> int:
	return idx.size() / 3

func is_empty() -> bool:
	return verts.is_empty()

# -----------------------------------------------------------------------------
# Core emitter
# -----------------------------------------------------------------------------
func _emit(P: PackedVector3Array, N: PackedVector3Array, I: PackedInt32Array, col: Color, C: PackedColorArray = PackedColorArray()) -> void:
	var base := verts.size()
	var nb := xf.basis.inverse().transposed()
	var use_c := C.size() == P.size()
	var wob := wobble
	var f := wobble_freq
	var e := 0.05 / maxf(f, 0.01)
	for i in P.size():
		var p: Vector3 = xf * P[i]
		var n: Vector3 = (nb * N[i]).normalized()
		if wob > 0.0:
			var q := p * f
			var d := _noise.get_noise_3dv(q)
			# gradient by finite differences -> perturb normal consistently
			var gx := (_noise.get_noise_3dv(q + Vector3(e * f, 0, 0)) - d) / e
			var gy := (_noise.get_noise_3dv(q + Vector3(0, e * f, 0)) - d) / e
			var gz := (_noise.get_noise_3dv(q + Vector3(0, 0, e * f)) - d) / e
			var g := Vector3(gx, gy, gz) * wob
			p += n * d * wob
			n = (n - (g - n * n.dot(g))).normalized()
		var c: Color = C[i] if use_c else col
		var ao := ao_mul
		if ground_ao > 0.0:
			ao *= lerpf(0.55, 1.0, smoothstep(ao_floor_y, ao_floor_y + ground_ao, p.y))
		if down_ao > 0.0 and n.y < 0.0:
			ao *= 1.0 - down_ao * (-n.y)
		c.a = clampf(ao * c.a, 0.0, 1.0)
		verts.append(p)
		norms.append(n)
		cols.append(c)
		if rest_uv:
			uv1.append(Vector2(p.x, p.y))
			uv2.append(Vector2(p.z, gloss))
		else:
			uv1.append(Vector2(gloss, glow))
			uv2.append(Vector2(sway, 0.0))
		if skinned:
			if weight_fn.is_valid():
				var bw: Array = weight_fn.call(p)
				bones.append_array(bw[0])
				weights.append_array(bw[1])
			else:
				bones.append_array(PackedInt32Array([bone, 0, 0, 0]))
				weights.append_array(PackedFloat32Array([1.0, 0.0, 0.0, 0.0]))
	for i in I.size():
		idx.append(I[i] + base)

static func _grid(I: PackedInt32Array, cols_n: int, rows_n: int, base := 0) -> void:
	## Triangulates a (cols_n+1) x (rows_n+1) vertex grid. Index = row*(cols_n+1)+col.
	var w := cols_n + 1
	for j in rows_n:
		for i in cols_n:
			var a := base + j * w + i
			var b := a + w
			I.append(a); I.append(b); I.append(a + 1)
			I.append(a + 1); I.append(b); I.append(b + 1)

# -----------------------------------------------------------------------------
# Primitives
# -----------------------------------------------------------------------------
func ellipsoid(c: Vector3, r: Vector3, col: Color, seg := 14, ring := 9, basis := Basis.IDENTITY, top_cut := 0.0) -> void:
	## UV ellipsoid. top_cut in 0..1 removes the bottom part (for domes: 0.5 = hemisphere).
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var I := PackedInt32Array()
	var th_max := PI * (1.0 - top_cut)
	for j in ring + 1:
		var th := float(j) / ring * th_max
		var st := sin(th)
		var ct := cos(th)
		for i in seg + 1:
			var ph := float(i) / seg * TAU
			var d := Vector3(st * cos(ph), ct, st * sin(ph))
			P.append(c + basis * (d * r))
			N.append(basis * Vector3(d.x / r.x, d.y / r.y, d.z / r.z))
	_grid(I, seg, ring)
	_emit(P, N, I, col)

func sphere(c: Vector3, r: float, col: Color, seg := 12, ring := 8) -> void:
	ellipsoid(c, Vector3(r, r, r), col, seg, ring)

func lathe(profile: PackedVector2Array, col: Color, seg := 16, base := Transform3D.IDENTITY, colors: PackedColorArray = PackedColorArray(), arc := TAU, close_bottom := false, close_top := false, phi0 := 0.0) -> void:
	## Surface of revolution around local Y. profile: Vector2(radius, height), bottom -> top.
	## Repeated consecutive points create a crease; a repeated point with a different
	## colour is a smooth, crisp colour band boundary instead.
	## Angles run from phi0 to phi0 - arc. Fabric folds (fold_* members) modulate the radius.
	var n := profile.size()
	if n < 2:
		return
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var C := PackedColorArray()
	var I := PackedInt32Array()
	var use_c := colors.size() == n
	var prof_n := PackedVector2Array()
	prof_n.resize(n)
	for j in n:
		# neighbours, skipping colour-break duplicates
		var jp := j - 1
		while jp >= 0 and profile[jp].is_equal_approx(profile[j]) and use_c and colors[jp] != colors[j]:
			jp -= 1
		var jn := j + 1
		while jn < n and profile[jn].is_equal_approx(profile[j]) and use_c and colors[jn] != colors[j]:
			jn += 1
		var t := Vector2.ZERO
		var has_prev := jp >= 0 and not profile[jp].is_equal_approx(profile[j])
		var has_next := jn < n and not profile[jn].is_equal_approx(profile[j])
		if has_prev and has_next:
			t = (profile[jn] - profile[j]).normalized() + (profile[j] - profile[jp]).normalized()
		elif has_next:
			t = profile[jn] - profile[j]
		elif has_prev:
			t = profile[j] - profile[jp]
		elif j < n - 1 and j + 2 < n:
			t = profile[j + 2] - profile[j]
		elif j > 1:
			t = profile[j] - profile[j - 2]
		t = t.normalized()
		prof_n[j] = Vector2(t.y, -t.x)
	var nb := base.basis.inverse().transposed()
	var folds := fold_n > 0 and fold_amp > 0.0
	for j in n:
		var pr := profile[j]
		var pn := prof_n[j]
		var famp := 0.0
		if folds:
			famp = fold_amp * clampf(inverse_lerp(fold_y1, fold_y0, pr.y), 0.0, 1.0)
		for i in seg + 1:
			var ph := phi0 - float(i) / seg * arc
			var cs := cos(ph)
			var sn := sin(ph)
			var r := pr.x
			var nn := Vector3(pn.x * cs, pn.y, pn.x * sn)
			if famp > 0.0:
				var fv := fold_value(ph)
				var fd := fold_deriv(ph)
				r *= 1.0 + famp * fv
				var drel := famp * fd / (1.0 + famp * fv)
				nn = Vector3(pn.x * (cs + drel * sn), pn.y, pn.x * (sn - drel * cs))
			P.append(base * Vector3(r * cs, pr.y, r * sn))
			N.append((nb * nn).normalized())
			if use_c:
				C.append(colors[j])
	_grid(I, seg, n - 1)
	if use_c:
		_emit(P, N, I, col, C)
	else:
		_emit(P, N, I, col)
	if close_bottom and profile[0].x > 0.001:
		var cb: Color = colors[0] if use_c else col
		disc(base * Vector3(0, profile[0].y, 0), profile[0].x, cb, base.basis, true, seg)
	if close_top and profile[n - 1].x > 0.001:
		var ct: Color = colors[n - 1] if use_c else col
		disc(base * Vector3(0, profile[n - 1].y, 0), profile[n - 1].x, ct, base.basis, false, seg)

## Fabric folds for lathe(): radius *= 1 + amp * f(phi), amp fades from fold_y0 to fold_y1.
var fold_n := 0
var fold_amp := 0.0
var fold_y0 := 0.0
var fold_y1 := 1.0
var fold_seed := 0.0

func fold_value(ph: float) -> float:
	var a := float(fold_n)
	return 0.6 * sin(a * ph + fold_seed) + 0.4 * sin((a + 3.0) * ph + fold_seed * 2.3)

func fold_deriv(ph: float) -> float:
	var a := float(fold_n)
	return 0.6 * a * cos(a * ph + fold_seed) + 0.4 * (a + 3.0) * cos((a + 3.0) * ph + fold_seed * 2.3)

func disc(c: Vector3, r: float, col: Color, basis := Basis.IDENTITY, facing_down := false, seg := 16) -> void:
	var P := PackedVector3Array([c])
	var nrm := basis * (Vector3.DOWN if facing_down else Vector3.UP)
	var N := PackedVector3Array([nrm])
	var I := PackedInt32Array()
	for i in seg + 1:
		var ph := float(i) / seg * TAU
		P.append(c + basis * Vector3(cos(ph) * r, 0, sin(ph) * r))
		N.append(nrm)
	for i in seg:
		if facing_down:
			I.append(0); I.append(i + 1); I.append(i + 2)
		else:
			I.append(0); I.append(i + 2); I.append(i + 1)
	_emit(P, N, I, col)

func capsule(a: Vector3, b: Vector3, ra: float, rb: float, col: Color, seg := 10, cap_rings := 4) -> void:
	## Tapered capsule (rounded cone) from a (radius ra) to b (radius rb).
	var axis := b - a
	var d := axis.length()
	if d < 0.0001:
		sphere(a, maxf(ra, rb), col, seg, cap_rings * 2)
		return
	var y := axis / d
	var basis := _basis_from_y(y)
	var s := clampf((ra - rb) / d, -0.99, 0.99)
	var alpha := asin(s)  # tangent angle
	var prof := PackedVector2Array()
	# bottom cap: angles from -90deg to alpha around center a
	for k in cap_rings + 1:
		var ang := lerpf(-PI * 0.5, alpha, float(k) / cap_rings)
		prof.append(Vector2(cos(ang) * ra, sin(ang) * ra))
	for k in cap_rings + 1:
		var ang := lerpf(alpha, PI * 0.5, float(k) / cap_rings)
		prof.append(Vector2(cos(ang) * rb, d + sin(ang) * rb))
	prof[0].x = 0.0
	prof[prof.size() - 1].x = 0.0
	lathe(prof, col, seg, Transform3D(basis, a))

func rounded_box(c: Vector3, size: Vector3, r: float, col: Color, sub := 2, basis := Basis.IDENTITY, taper := 0.0, colors_by_face: Dictionary = {}) -> void:
	## Rounded box centred at c. `sub` = segments per rounded edge quarter (each face covers 45deg).
	## taper > 0 shrinks the top (adobe walls), applied in local space.
	var h := size * 0.5
	r = minf(r, minf(h.x, minf(h.y, h.z)) * 0.98)
	var inner := h - Vector3(r, r, r)
	var coords := [_axis_coords(h.x, r, sub), _axis_coords(h.y, r, sub), _axis_coords(h.z, r, sub)]
	var faces := [
		[Vector3(1, 0, 0), 2, -1.0, 1, 1.0, 0],
		[Vector3(-1, 0, 0), 2, 1.0, 1, 1.0, 1],
		[Vector3(0, 1, 0), 0, 1.0, 2, -1.0, 2],
		[Vector3(0, -1, 0), 0, 1.0, 2, 1.0, 3],
		[Vector3(0, 0, 1), 0, 1.0, 1, 1.0, 4],
		[Vector3(0, 0, -1), 0, -1.0, 1, 1.0, 5],
	]
	var face_names := ["px", "nx", "py", "ny", "pz", "nz"]
	for fd in faces:
		var nrm: Vector3 = fd[0]
		var ua: int = fd[1]
		var us: float = fd[2]
		var va: int = fd[3]
		var vs: float = fd[4]
		var cu: PackedFloat32Array = coords[ua]
		var cv: PackedFloat32Array = coords[va]
		var P := PackedVector3Array()
		var N := PackedVector3Array()
		var I := PackedInt32Array()
		var na := 0 if nrm.x != 0.0 else (1 if nrm.y != 0.0 else 2)
		var nsign := nrm[na]
		for j in cv.size():
			for i in cu.size():
				var q := Vector3.ZERO
				q[na] = h[na] * nsign
				q[ua] = cu[i] * us
				q[va] = cv[j] * vs
				var inn := Vector3(clampf(q.x, -inner.x, inner.x), clampf(q.y, -inner.y, inner.y), clampf(q.z, -inner.z, inner.z))
				var dd := q - inn
				var nn := nrm if dd.length_squared() < 1e-10 else dd.normalized()
				var p := inn + nn * r
				if taper != 0.0:
					var k := 1.0 - taper * (p.y + h.y) / maxf(size.y, 0.001)
					p.x *= k
					p.z *= k
					nn = (nn + Vector3(0, taper * (absf(nn.x) + absf(nn.z)) * 0.5, 0)).normalized()
				P.append(c + basis * p)
				N.append(basis * nn)
		_grid(I, cu.size() - 1, cv.size() - 1)
		var fc: Color = colors_by_face.get(face_names[faces.find(fd)], col)
		_emit(P, N, I, fc)

static func _axis_coords(h: float, r: float, sub: int) -> PackedFloat32Array:
	## Grid coordinates along one axis of a rounded box face, dense in the rounded zones.
	var out := PackedFloat32Array()
	var inner := h - r
	sub = maxi(sub, 1)
	for k in range(sub, -1, -1):
		out.append(-(inner + r * tan(PI * 0.25 * float(k) / sub)))
	if inner > 0.0005:
		for k in range(sub + 1):
			out.append(inner + r * tan(PI * 0.25 * float(k) / sub))
	else:
		for k in range(1, sub + 1):
			out.append(inner + r * tan(PI * 0.25 * float(k) / sub))
	return out

func cube(c: Vector3, size: Vector3, col: Color, basis := Basis.IDENTITY, colors_by_face: Dictionary = {}) -> void:
	## Hard-edged box, 24 vertices (far LODs, small details).
	var h := size * 0.5
	var faces := [
		[Vector3(1, 0, 0), Vector3(0, 0, -1), Vector3(0, 1, 0), "px"], [Vector3(-1, 0, 0), Vector3(0, 0, 1), Vector3(0, 1, 0), "nx"],
		[Vector3(0, 1, 0), Vector3(1, 0, 0), Vector3(0, 0, -1), "py"], [Vector3(0, -1, 0), Vector3(1, 0, 0), Vector3(0, 0, 1), "ny"],
		[Vector3(0, 0, 1), Vector3(1, 0, 0), Vector3(0, 1, 0), "pz"], [Vector3(0, 0, -1), Vector3(-1, 0, 0), Vector3(0, 1, 0), "nz"],
	]
	for f in faces:
		var n: Vector3 = f[0]
		var u: Vector3 = f[1]
		var v: Vector3 = f[2]
		var hn := absf(n.dot(h))
		var hu := absf(u.dot(h))
		var hv := absf(v.dot(h))
		var o := c + basis * (n * hn)
		var a := o + basis * (-u * hu - v * hv)
		var b := o + basis * (u * hu - v * hv)
		var cc := o + basis * (u * hu + v * hv)
		var d := o + basis * (-u * hu + v * hv)
		var bn := (basis * n).normalized()
		var P := PackedVector3Array([a, b, cc, d])
		var N := PackedVector3Array([bn, bn, bn, bn])
		var I := PackedInt32Array()
		_quad_oriented(I, 0, 1, 2, 3, P, bn)
		_emit(P, N, I, colors_by_face.get(f[3], col))

func box(c: Vector3, size: Vector3, col: Color, basis := Basis.IDENTITY) -> void:
	## Hard-edged box (cheap). Prefer rounded_box for the clay look.
	rounded_box(c, size, minf(0.02, minf(size.x, minf(size.y, size.z)) * 0.2), col, 1, basis)

func tube(points: PackedVector3Array, radii: PackedFloat32Array, col: Color, seg := 8, cap_start := true, cap_end := true, flatten := 1.0, colors: PackedColorArray = PackedColorArray(), up_hint := Vector3.UP) -> void:
	## Sweep a (possibly elliptical: flatten < 1) circle along a polyline, with rounded caps.
	var n := points.size()
	if n < 2:
		return
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	var cl := PackedColorArray()
	var use_c := colors.size() == n
	var t0 := (points[1] - points[0]).normalized()
	var t1 := (points[n - 1] - points[n - 2]).normalized()
	if cap_start:
		for k in range(3, 0, -1):
			var a := PI * 0.5 * float(k) / 3.0
			pts.append(points[0] - t0 * sin(a) * radii[0] * 0.9)
			rad.append(maxf(cos(a) * radii[0], radii[0] * 0.02))
			if use_c: cl.append(colors[0])
	for i in n:
		pts.append(points[i])
		rad.append(radii[i])
		if use_c: cl.append(colors[i])
	if cap_end:
		for k in range(1, 4):
			var a := PI * 0.5 * float(k) / 3.0
			pts.append(points[n - 1] + t1 * sin(a) * radii[n - 1] * 0.9)
			rad.append(maxf(cos(a) * radii[n - 1], radii[n - 1] * 0.02))
			if use_c: cl.append(colors[n - 1])
	var m := pts.size()
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var C := PackedColorArray()
	var I := PackedInt32Array()
	var prev_t := (pts[1] - pts[0]).normalized()
	var nn := up_hint.cross(prev_t)
	if nn.length_squared() < 1e-6:
		nn = Vector3.RIGHT.cross(prev_t)
	nn = nn.normalized()
	for k in m:
		var t: Vector3
		if k == 0:
			t = (pts[1] - pts[0])
		elif k == m - 1:
			t = (pts[m - 1] - pts[m - 2])
		else:
			t = (pts[k + 1] - pts[k - 1])
		if t.length_squared() < 1e-12:
			t = prev_t
		t = t.normalized()
		# parallel transport
		var axis := prev_t.cross(t)
		if axis.length_squared() > 1e-10:
			var ang := prev_t.angle_to(t)
			nn = nn.rotated(axis.normalized(), ang)
		nn = (nn - t * nn.dot(t)).normalized()
		var bn := t.cross(nn)
		prev_t = t
		var rx := rad[k]
		var ry := rad[k] * flatten
		for i in seg + 1:
			var th := float(i) / seg * TAU
			var cs := cos(th)
			var sn := sin(th)
			P.append(pts[k] + nn * cs * rx + bn * sn * ry)
			N.append((nn * cs / maxf(rx, 1e-5) + bn * sn / maxf(ry, 1e-5)).normalized())
			if use_c: C.append(cl[k])
	_grid(I, seg, m - 1)
	if use_c:
		_emit(P, N, I, col, C)
	else:
		_emit(P, N, I, col)

func torus(c: Vector3, R: float, r: float, col: Color, seg := 18, rseg := 8, basis := Basis.IDENTITY, squash := 1.0) -> void:
	var prof := PackedVector2Array()
	for k in rseg + 1:
		var a := -PI * 0.5 - float(k) / rseg * TAU
		prof.append(Vector2(R + cos(a) * r, sin(a) * r * squash))
	# profile goes around the tube: reverse so the normal points outward
	prof.reverse()
	lathe(prof, col, seg, Transform3D(basis, c))

func extrude(poly: PackedVector2Array, depth: float, col: Color, base := Transform3D.IDENTITY, bevel := 0.0, back_face := true, side_col: Variant = null) -> void:
	## Extrude a 2D polygon (x right, y up) along local Z. Front face at +depth/2.
	var n := poly.size()
	if n < 3:
		return
	var pl := poly.duplicate()
	if _signed_area(pl) < 0.0:
		pl.reverse()
	var tris := Geometry2D.triangulate_polygon(pl)
	if tris.is_empty():
		return
	var zf := depth * 0.5
	var inset := pl
	if bevel > 0.0:
		inset = _inset_polygon(pl, bevel)
	var scol: Color = col if side_col == null else side_col
	# front
	_flat_face(inset, tris, zf, Vector3(0, 0, 1), col, base)
	if back_face:
		_flat_face(inset, tris, -zf, Vector3(0, 0, -1), col, base)
	# sides (+ bevel rings)
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var I := PackedInt32Array()
	for i in n:
		var a := pl[i]
		var b := pl[(i + 1) % n]
		var e := (b - a)
		var on := Vector2(e.y, -e.x).normalized()
		var nrm := Vector3(on.x, on.y, 0)
		var zb := -zf if back_face else -zf
		var za := zf - bevel
		var zb2 := zb + (bevel if back_face else 0.0)
		var v0 := P.size()
		P.append(Vector3(a.x, a.y, za)); P.append(Vector3(b.x, b.y, za))
		P.append(Vector3(a.x, a.y, zb2)); P.append(Vector3(b.x, b.y, zb2))
		for _k in 4: N.append(nrm)
		_quad_oriented(I, v0, v0 + 1, v0 + 3, v0 + 2, P, nrm)
		if bevel > 0.0:
			var ia := inset[i]
			var ib := inset[(i + 1) % n]
			var bn := (nrm + Vector3(0, 0, 1)).normalized()
			var v1 := P.size()
			P.append(Vector3(ia.x, ia.y, zf)); P.append(Vector3(ib.x, ib.y, zf))
			P.append(Vector3(a.x, a.y, za)); P.append(Vector3(b.x, b.y, za))
			for _k in 4: N.append(bn)
			_quad_oriented(I, v1, v1 + 1, v1 + 3, v1 + 2, P, bn)
			if back_face:
				var bn2 := (nrm + Vector3(0, 0, -1)).normalized()
				var v2 := P.size()
				P.append(Vector3(a.x, a.y, zb2)); P.append(Vector3(b.x, b.y, zb2))
				P.append(Vector3(ia.x, ia.y, -zf)); P.append(Vector3(ib.x, ib.y, -zf))
				for _k in 4: N.append(bn2)
				_quad_oriented(I, v2, v2 + 1, v2 + 3, v2 + 2, P, bn2)
	var save := xf
	xf = xf * base
	_emit(P, N, I, scol)
	xf = save

func _flat_face(pl: PackedVector2Array, tris: PackedInt32Array, z: float, nrm: Vector3, col: Color, base: Transform3D) -> void:
	var P := PackedVector3Array()
	var N := PackedVector3Array()
	var I := PackedInt32Array()
	for p in pl:
		P.append(Vector3(p.x, p.y, z))
		N.append(nrm)
	for t in range(0, tris.size(), 3):
		_tri_oriented(I, tris[t], tris[t + 1], tris[t + 2], P, nrm)
	var save := xf
	xf = xf * base
	_emit(P, N, I, col)
	xf = save

static func _tri_oriented(I: PackedInt32Array, a: int, b: int, c: int, P: PackedVector3Array, outward: Vector3) -> void:
	var cr := (P[b] - P[a]).cross(P[c] - P[a])
	if cr.dot(outward) > 0.0:
		I.append(a); I.append(c); I.append(b)
	else:
		I.append(a); I.append(b); I.append(c)

static func _quad_oriented(I: PackedInt32Array, a: int, b: int, c: int, d: int, P: PackedVector3Array, outward: Vector3) -> void:
	_tri_oriented(I, a, b, c, P, outward)
	_tri_oriented(I, a, c, d, P, outward)

static func _signed_area(pl: PackedVector2Array) -> float:
	var s := 0.0
	for i in pl.size():
		var a := pl[i]
		var b := pl[(i + 1) % pl.size()]
		s += a.x * b.y - b.x * a.y
	return s * 0.5

static func _inset_polygon(pl: PackedVector2Array, d: float) -> PackedVector2Array:
	var n := pl.size()
	var out := PackedVector2Array()
	out.resize(n)
	for i in n:
		var p0 := pl[(i - 1 + n) % n]
		var p1 := pl[i]
		var p2 := pl[(i + 1) % n]
		var e0 := (p1 - p0).normalized()
		var e1 := (p2 - p1).normalized()
		var n0 := Vector2(-e0.y, e0.x)  # inward for CCW
		var n1 := Vector2(-e1.y, e1.x)
		var bis := (n0 + n1)
		if bis.length_squared() < 1e-8:
			bis = n0
		bis = bis.normalized()
		var cosv := maxf(bis.dot(n0), 0.35)
		out[i] = p1 + bis * (d / cosv)
	return out

func quad(a: Vector3, b: Vector3, c: Vector3, d: Vector3, col: Color, double_sided := false) -> void:
	## Quad a-b-c-d given counter-clockwise when seen from the front.
	var nrm := (b - a).cross(c - a).normalized()
	var P := PackedVector3Array([a, b, c, d])
	var N := PackedVector3Array([nrm, nrm, nrm, nrm])
	var I := PackedInt32Array()
	_quad_oriented(I, 0, 1, 2, 3, P, nrm)
	_emit(P, N, I, col)
	if double_sided:
		var N2 := PackedVector3Array([-nrm, -nrm, -nrm, -nrm])
		var I2 := PackedInt32Array()
		_quad_oriented(I2, 0, 1, 2, 3, P, -nrm)
		_emit(P, N2, I2, col)

func leaf(base_p: Vector3, dir: Vector3, length: float, width: float, droop: float, col: Color, tip_col: Color, seg := 6, thickness := 0.25, side := Vector3.ZERO, sides := 6, cap := true) -> void:
	## Thick, chunky clay leaf (palm fronds, agave): a flattened tube along a drooping arc.
	var d := dir.normalized()
	var sd := side if side != Vector3.ZERO else d.cross(Vector3.UP)
	if sd.length_squared() < 1e-6:
		sd = Vector3.RIGHT
	sd = sd.normalized()
	var up := sd.cross(d).normalized()
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	var cl := PackedColorArray()
	for k in seg + 1:
		var t := float(k) / seg
		var p := base_p + d * (t * length) + Vector3.DOWN * (droop * length * t * t)
		pts.append(p)
		rad.append(width * 0.5 * sin(PI * clampf(t * 0.92 + 0.06, 0.0, 1.0)) + width * 0.04)
		cl.append(col.lerp(tip_col, t))
	tube(pts, rad, col, sides, false, cap, thickness, cl, up)

# -----------------------------------------------------------------------------
# Composition helpers
# -----------------------------------------------------------------------------
func append(other: ClayMesh, t := Transform3D.IDENTITY) -> void:
	var base := verts.size()
	var nb := t.basis.inverse().transposed()
	for i in other.verts.size():
		verts.append(t * other.verts[i])
		norms.append((nb * other.norms[i]).normalized())
	cols.append_array(other.cols)
	if rest_uv and other.rest_uv:
		for i in other.verts.size():
			var p := verts[base + i]
			uv1.append(Vector2(p.x, p.y))
			uv2.append(Vector2(p.z, other.uv2[i].y))
		if skinned and other.skinned:
			bones.append_array(other.bones)
			weights.append_array(other.weights)
	else:
		uv1.append_array(other.uv1)
		uv2.append_array(other.uv2)
	for i in other.idx:
		idx.append(i + base)

func push(t: Transform3D) -> Transform3D:
	var old := xf
	xf = xf * t
	return old

func pop(old: Transform3D) -> void:
	xf = old

func aabb() -> AABB:
	if verts.is_empty():
		return AABB()
	var a := AABB(verts[0], Vector3.ZERO)
	for v in verts:
		a = a.expand(v)
	return a

func commit(mesh: ArrayMesh = null, compress := true) -> ArrayMesh:
	if mesh == null:
		mesh = ArrayMesh.new()
	if verts.is_empty():
		return mesh
	var arr := []
	arr.resize(Mesh.ARRAY_MAX)
	arr[Mesh.ARRAY_VERTEX] = verts
	arr[Mesh.ARRAY_NORMAL] = norms
	arr[Mesh.ARRAY_COLOR] = cols
	arr[Mesh.ARRAY_TEX_UV] = uv1
	arr[Mesh.ARRAY_TEX_UV2] = uv2
	arr[Mesh.ARRAY_INDEX] = idx
	var flags := 0
	if skinned:
		arr[Mesh.ARRAY_BONES] = bones
		arr[Mesh.ARRAY_WEIGHTS] = weights
	elif compress and not rest_uv:
		flags = Mesh.ARRAY_FLAG_COMPRESS_ATTRIBUTES
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arr, [], {}, flags)
	return mesh

static func _basis_from_y(y: Vector3) -> Basis:
	y = y.normalized()
	var x := Vector3.FORWARD.cross(y) if absf(y.dot(Vector3.FORWARD)) < 0.95 else Vector3.RIGHT.cross(y)
	x = x.normalized()
	var z := x.cross(y).normalized()
	return Basis(x, y, z)

static func basis_y_to(y: Vector3) -> Basis:
	return _basis_from_y(y)
