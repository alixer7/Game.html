class_name WeaponBuilder
extends RefCounted
## Clay-style weapons and shields. Meshes are built around the grip centre,
## blade toward -Z, cutting edge toward -Y (matches the hand grip frame).

const SWORDS := {
	# reach = blade length; speed/damage multipliers used by combat
	"saif": {"blade": 0.78, "width": 0.034, "curve": 0.09, "guard": Color(0.78, 0.6, 0.26), "grip": Color(0.3, 0.18, 0.1), "steel": Color(0.78, 0.8, 0.84)},
	"shamshir": {"blade": 0.86, "width": 0.032, "curve": 0.16, "guard": Color(0.7, 0.7, 0.72), "grip": Color(0.2, 0.14, 0.12), "steel": Color(0.72, 0.74, 0.8)},
	"broad": {"blade": 0.9, "width": 0.05, "curve": 0.0, "guard": Color(0.55, 0.42, 0.25), "grip": Color(0.36, 0.22, 0.12), "steel": Color(0.7, 0.72, 0.75)},
	"dagger": {"blade": 0.34, "width": 0.03, "curve": 0.05, "guard": Color(0.78, 0.6, 0.26), "grip": Color(0.4, 0.2, 0.12), "steel": Color(0.8, 0.82, 0.86)},
	"rusty": {"blade": 0.76, "width": 0.04, "curve": 0.1, "guard": Color(0.4, 0.32, 0.25), "grip": Color(0.25, 0.18, 0.14), "steel": Color(0.55, 0.5, 0.46)},
	"club": {"blade": 0.7, "width": 0.07, "curve": 0.0, "guard": Color(0.4, 0.28, 0.18), "grip": Color(0.42, 0.3, 0.18), "steel": Color(0.5, 0.36, 0.22)},
}

static var _cache := {}

static func sword(kind := "saif") -> ArrayMesh:
	if _cache.has("sword_" + kind):
		return _cache["sword_" + kind]
	var d: Dictionary = SWORDS.get(kind, SWORDS.saif)
	var cm := ClayMesh.new(false, true)
	cm.down_ao = 0.1
	var L: float = d.blade
	var w: float = d.width
	var curve: float = d.curve
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	var n := 9
	for i in n + 1:
		var t := float(i) / n
		var z := -0.07 - t * L
		var y := curve * t * t
		pts.append(Vector3(0, y, z))
		var taper := 1.0 - pow(t, 2.2) * 0.86
		rad.append(w * taper * (1.0 + 0.25 * sin(t * PI) * (1.0 if curve > 0.0 else 0.0)))
	cm.gloss = 0.85
	if kind == "club":
		cm.gloss = 0.05
		cm.capsule(Vector3(0, 0, -0.06), Vector3(0, 0, -0.06 - L), 0.03, 0.055, d.steel, 10, 4)
	else:
		cm.tube(pts, rad, d.steel, 10, true, true, 0.17, PackedColorArray(), Vector3.RIGHT)
		# fuller line on each face
		cm.gloss = 0.6
		var fp := PackedVector3Array()
		var fr := PackedFloat32Array()
		for i in range(1, 6):
			fp.append(pts[i] + Vector3(0, 0.004, 0))
			fr.append(rad[i] * 0.22)
		cm.tube(fp, fr, (d.steel as Color).darkened(0.18), 6, true, true, 1.15, PackedColorArray(), Vector3.RIGHT)
	cm.gloss = 0.7
	# guard (quillons along the edge/back axis), grip and pommel
	cm.capsule(Vector3(0, -0.06, -0.065), Vector3(0, 0.06, -0.065), 0.013, 0.013, d.guard, 8, 2)
	cm.sphere(Vector3(0, -0.068, -0.055), 0.016, d.guard, 8, 5)
	cm.sphere(Vector3(0, 0.068, -0.055), 0.016, d.guard, 8, 5)
	cm.gloss = 0.1
	cm.capsule(Vector3(0, 0, 0.065), Vector3(0, 0, -0.055), 0.017, 0.016, d.grip, 8, 2)
	cm.gloss = 0.7
	cm.sphere(Vector3(0, -0.006, 0.082), 0.022, d.guard, 10, 6)
	var m := cm.commit(null, false)
	m.surface_set_material(0, Assets.mat_skinned)
	_cache["sword_" + kind] = m
	return m

static func blade_length(kind := "saif") -> float:
	return float((SWORDS.get(kind, SWORDS.saif) as Dictionary).blade) + 0.07

static func scabbard(kind := "saif") -> ArrayMesh:
	if _cache.has("scab_" + kind):
		return _cache["scab_" + kind]
	var d: Dictionary = SWORDS.get(kind, SWORDS.saif)
	var cm := ClayMesh.new(false, true)
	var L: float = d.blade
	var w: float = d.width * 1.35
	var pts := PackedVector3Array()
	var rad := PackedFloat32Array()
	for i in 8:
		var t := float(i) / 7.0
		pts.append(Vector3(0, (d.curve as float) * t * t, -0.07 - t * (L + 0.02)))
		rad.append(w * (1.0 - pow(t, 2.0) * 0.6))
	var leather := Color(0.36, 0.2, 0.12)
	cm.gloss = 0.15
	cm.tube(pts, rad, leather, 10, true, true, 0.42, PackedColorArray(), Vector3.RIGHT)
	cm.gloss = 0.7
	cm.torus(pts[0] + Vector3(0, 0, -0.01), w * 1.05, 0.008, d.guard, 12, 5, ClayMesh.basis_y_to(Vector3(0, 0, -1)) * Basis.from_scale(Vector3(0.5, 1, 1)))
	cm.torus(pts[3], w * 0.9, 0.007, d.guard, 12, 5, ClayMesh.basis_y_to((pts[4] - pts[2]).normalized()) * Basis.from_scale(Vector3(0.5, 1, 1)))
	cm.sphere(pts[7], w * 0.5, d.guard, 8, 5)
	var m := cm.commit(null, false)
	m.surface_set_material(0, Assets.mat_skinned)
	_cache["scab_" + kind] = m
	return m

static func shield(kind := "round") -> ArrayMesh:
	## Round leather/wood shield (daraqa). Faces local -X (outward from the left forearm).
	if _cache.has("shield_" + kind):
		return _cache["shield_" + kind]
	var cm := ClayMesh.new(false, true)
	var r := 0.3 if kind == "round" else 0.36
	var face := Color(0.55, 0.33, 0.18) if kind == "round" else Color(0.42, 0.48, 0.52)
	var rim := Color(0.72, 0.55, 0.25)
	var prof := PackedVector2Array([Vector2(0.0, 0.0), Vector2(r * 0.5, -0.012), Vector2(r * 0.92, -0.04), Vector2(r, -0.055), Vector2(r * 0.97, -0.075), Vector2(r * 0.6, -0.06), Vector2(0.0, -0.05)])
	# dome profile revolves around local Y; rotate so the dome bulges toward -X
	var base := Transform3D(Basis(Vector3.FORWARD, -PI * 0.5), Vector3(-0.07, 0, 0))
	cm.gloss = 0.12
	cm.lathe(prof, face, 22, base, PackedColorArray([face, face, face.darkened(0.08), rim, rim, face.darkened(0.3), face.darkened(0.3)]))
	cm.gloss = 0.75
	cm.sphere(base * Vector3(0, 0.012, 0), 0.06, rim, 12, 7)
	for k in 6:
		var a := TAU * k / 6.0
		cm.sphere(base * Vector3(cos(a) * r * 0.66, -0.028, sin(a) * r * 0.66), 0.018, rim, 8, 5)
	var m := cm.commit(null, false)
	m.surface_set_material(0, Assets.mat_skinned)
	_cache["shield_" + kind] = m
	return m

static func cane() -> ArrayMesh:
	if _cache.has("cane"):
		return _cache["cane"]
	var cm := ClayMesh.new(false, true)
	var wood := Color(0.45, 0.3, 0.17)
	cm.capsule(Vector3(0, 0.04, 0), Vector3(0, -0.95, 0.0), 0.016, 0.013, wood, 8, 2)
	cm.tube(PackedVector3Array([Vector3(0, 0.03, 0), Vector3(0, 0.1, -0.03), Vector3(0, 0.1, -0.1), Vector3(0, 0.05, -0.12)]), PackedFloat32Array([0.016, 0.016, 0.015, 0.014]), wood, 8)
	var m := cm.commit(null, false)
	m.surface_set_material(0, Assets.mat_skinned)
	_cache["cane"] = m
	return m
