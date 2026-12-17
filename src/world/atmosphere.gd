class_name Atmosphere
extends RefCounted
## CPU port of the sky shader's single-scattering model. Used to derive physically
## consistent sun-light colour, ambient light and fog colours for any sun position.

const RE := 6360e3
const RA := 6420e3
const BR := Vector3(5.802e-6, 13.558e-6, 33.1e-6)
const BM := 3.996e-6
const BM_EXT := 4.44e-6
const BO := Vector3(0.650e-6, 1.881e-6, 0.085e-6)
const HR := 8000.0
const HM := 1200.0

static func _ray_sphere(ro: Vector3, rd: Vector3, r: float) -> Vector2:
	var b := ro.dot(rd)
	var c := ro.dot(ro) - r * r
	var d := b * b - c
	if d < 0.0:
		return Vector2(-1, -1)
	d = sqrt(d)
	return Vector2(-b - d, -b + d)

static func _dens(h: float) -> Vector3:
	return Vector3(exp(-h / HR), exp(-h / HM), maxf(0.0, 1.0 - absf(h - 25000.0) / 15000.0))

static func _exp3(v: Vector3) -> Vector3:
	return Vector3(exp(v.x), exp(v.y), exp(v.z))

static func transmittance(sd: Vector3, mie_scale := 1.0) -> Vector3:
	## Fraction of sunlight reaching the ground for a sun in direction sd.
	var ro := Vector3(0, RE + 80.0, 0)
	if _ray_sphere(ro, sd, RE).x > 0.0:
		# sun below the horizon: fade smoothly through twilight
		var t := transmittance(Vector3(sd.x, 0.002, sd.z).normalized(), mie_scale)
		return t * clampf(1.0 + sd.y * 25.0, 0.0, 1.0)
	var tl := _ray_sphere(ro, sd, RA)
	var steps := 12
	var dl := tl.y / steps
	var od := Vector3.ZERO
	for j in steps:
		var q := ro + sd * ((j + 0.5) * dl)
		od += _dens(q.length() - RE) * dl
	var tau := BR * od.x + Vector3.ONE * (BM_EXT * mie_scale * od.y) + BO * od.z
	return _exp3(-tau)

static func sky_radiance(rd: Vector3, sd: Vector3, mie_scale := 1.0, sun_intensity := 22.0, steps := 10) -> Vector3:
	var ro := Vector3(0, RE + 80.0, 0)
	rd.y = maxf(rd.y, -0.02)
	rd = rd.normalized()
	var ta := _ray_sphere(ro, rd, RA)
	var tmax := ta.y
	var tg := _ray_sphere(ro, rd, RE)
	if tg.x > 0.0:
		tmax = tg.x
	var dt := tmax / steps
	var sr := Vector3.ZERO
	var sm := Vector3.ZERO
	var od := Vector3.ZERO
	for i in steps:
		var p := ro + rd * ((i + 0.5) * dt)
		var h := p.length() - RE
		var d := _dens(h) * dt
		od += d
		if _ray_sphere(p, sd, RE).x > 0.0:
			continue
		var tl := _ray_sphere(p, sd, RA)
		var dl := tl.y / 4.0
		var odl := Vector3.ZERO
		for j in 4:
			var q := p + sd * ((j + 0.5) * dl)
			odl += _dens(q.length() - RE) * dl
		var tau := BR * (od.x + odl.x) + Vector3.ONE * (BM_EXT * mie_scale * (od.y + odl.y)) + BO * (od.z + odl.z)
		var att := _exp3(-tau)
		sr += att * d.x
		sm += att * d.y
	var mu := rd.dot(sd)
	var pr := 3.0 / (16.0 * PI) * (1.0 + mu * mu)
	var g := 0.76
	var pm := 3.0 / (8.0 * PI) * ((1.0 - g * g) * (1.0 + mu * mu)) / ((2.0 + g * g) * pow(1.0 + g * g - 2.0 * g * mu, 1.5))
	var col := sr * BR * pr + sm * (BM * mie_scale * pm)
	return col * sun_intensity

static func to_color(v: Vector3) -> Color:
	return Color(v.x, v.y, v.z, 1.0)
