class_name ChunkBuilder
extends RefCounted
## Builds everything one world chunk needs at a given LOD: terrain mesh, merged
## architecture meshes (shadow-casting body + small details), instance lists for
## props / vegetation and plain-data collision. Pure data: runs on worker threads.
## lod 0 = near (full detail + collision), lod 1 = far (silhouettes only).

const D = preload("res://src/world/world_def.gd")

static var layout: CityLayout

static func build(key: Vector2i, lod: int, with_terrain := true) -> Dictionary:
	var out := {"key": key, "lod": lod}
	if with_terrain:
		out.terrain = Terrain.chunk_mesh(key.x, key.y, 1 if lod == 0 else 2)
		out.terrain.surface_set_material(0, Assets.mat_terrain)
	var entries: Dictionary = layout.chunks.get(key, {}) if layout else {}
	var body := ClayMesh.new()
	var det := ClayMesh.new()
	var wat := ClayMesh.new()
	wat.push(Transform3D.IDENTITY)
	var col := {"box": [], "cyl": [], "water": wat}
	for e in entries.get("b", []):
		_building(e, body, det, lod, col)
	var inst := {}
	for p in entries.get("p", []):
		_prop_instance(p, inst)
	scatter(key, lod, inst)
	if not body.is_empty():
		out.body = body.commit()
		out.body.surface_set_material(0, Assets.mat_clay)
	if lod == 0 and not det.is_empty():
		out.detail = det.commit()
		out.detail.surface_set_material(0, Assets.mat_clay)
	col.erase("water")
	if not wat.is_empty():
		out.water = wat.commit()
		out.water.surface_set_material(0, Assets.mat_water_still)
	out.inst = inst
	if lod == 0:
		out.col = col
		out.hshape = Terrain.chunk_shape(key.x, key.y)
	return out

static func entry_xf(e: Dictionary) -> Transform3D:
	return Transform3D(Basis(Vector3.UP, float(e.yaw)), e.p)

static func _building(e: Dictionary, body: ClayMesh, det: ClayMesh, lod: int, col: Dictionary) -> void:
	var xf := entry_xf(e)
	match String(e.kind):
		"house":
			var o1 := body.push(xf)
			var o2 := det.push(xf)
			BuildingKit.house(body, e.spec, lod, det if lod == 0 else body)
			body.pop(o1)
			det.pop(o2)
			for c in BuildingKit.house_collision(e.spec):
				col.box.append([xf * Transform3D(c[2], c[0]), c[1]])
		"wall":
			var a: Vector3 = e.spec.a
			var b: Vector3 = e.spec.b
			var h: float = e.spec.h
			BuildingKit.wall_segment(body, a, b, h, lod)
			var dir := b - a
			dir.y = 0.0
			var yaw := atan2(dir.x, dir.z)
			var base_y := minf(a.y, b.y) - 1.5
			var top := maxf(a.y, b.y) + h
			var mid := (a + b) * 0.5
			col.box.append([Transform3D(Basis(Vector3.UP, yaw), Vector3(mid.x, (base_y + top) * 0.5, mid.z)), Vector3(3.2, top - base_y, dir.length() + 0.4)])
		"tower":
			var r: float = e.spec.r
			var h: float = e.spec.h
			BuildingKit.tower(body, e.p, r, h, lod)
			col.cyl.append([Transform3D(Basis.IDENTITY, e.p + Vector3(0, h * 0.5 - 1.0, 0)), r, h + 2.0])
		"gate":
			BuildingKit.gate(body, xf, lod)
			# side blocks, lintel, towers (passage along local Z stays open)
			for s: float in [-1.0, 1.0]:
				col.box.append([xf * Transform3D(Basis.IDENTITY, Vector3(s * 5.5, 7.5, 0)), Vector3(4.0, 17.0, 9.0)])
				col.cyl.append([xf * Transform3D(Basis.IDENTITY, Vector3(s * 8.5, 8.0, 0)), 3.6, 19.0])
			col.box.append([xf * Transform3D(Basis.IDENTITY, Vector3(0, 12.5, 0)), Vector3(7.0, 5.0, 9.0)])
		_:
			Landmarks.build(e, body, det, lod, col)

static func _prop_instance(p: Dictionary, inst: Dictionary) -> void:
	var kind: String = p.kind
	var s: float = p.get("s", 1.0)
	var xf := Transform3D(Basis(Vector3.UP, float(p.yaw)).scaled(Vector3(s, s, s)), p.p)
	if not inst.has(kind):
		inst[kind] = []
	inst[kind].append(xf)

# -----------------------------------------------------------------------------
# Countryside scatter (deterministic per chunk)
# -----------------------------------------------------------------------------
static func scatter(key: Vector2i, lod: int, inst: Dictionary) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(key) & 0x7fffffff
	var x0 := key.x * D.CHUNK
	var z0 := key.y * D.CHUNK
	var tries := 70 if lod == 0 else 30
	for t in tries:
		var x := x0 + rng.randf() * D.CHUNK
		var z := z0 + rng.randf() * D.CHUNK
		var r := rng.randf()
		var yaw := rng.randf() * TAU
		var s := rng.randf_range(0.8, 1.2)
		if D.in_city(Vector2(x, z), -14.0):
			continue
		var h := Terrain.height(x, z)
		if h < 0.6:
			continue
		var gc := Terrain.ground_class(x, z)
		var ri: Array = D.river_info(Vector2(x, z))
		var near_water := float(ri[0]) < 24.0 and float(ri[0]) > D.RIVER_WIDTH * 0.5 + 2.0
		var oasis := Vector2(x, z).distance_to(D.SITES.oasis) < 90.0
		var kind := ""
		if near_water or oasis:
			kind = "palm" if r < 0.55 else ("palm_tall" if r < 0.7 else ("bush" if r < 0.9 else "reeds"))
		elif gc < 32:        # grass
			kind = "tree_olive" if r < 0.12 else ("tree_round" if r < 0.2 else ("cypress" if r < 0.24 else ("bush" if r < 0.6 else ("bush_flower" if r < 0.7 else "rock"))))
		elif gc < 96:        # sand
			if r < 0.05:
				kind = "palm"
			elif r < 0.25:
				kind = "rock"
			elif r < 0.3:
				kind = "rock_big"
		elif gc < 160:       # road
			continue
		elif gc < 224:       # fields
			kind = "tree_orange" if r < 0.08 else ("bush" if r < 0.2 else "")
		else:                # rock
			kind = "rock_big" if r < 0.35 else ("rock" if r < 0.8 else "")
		if kind == "":
			continue
		if lod > 0 and not (kind.begins_with("palm") or kind.begins_with("tree") or kind == "cypress" or kind == "rock_big"):
			continue
		if not inst.has(kind):
			inst[kind] = []
		inst[kind].append(Transform3D(Basis(Vector3.UP, yaw).scaled(Vector3(s, s, s)), Vector3(x, h - 0.05, z)))
	if lod == 0:
		# grass tufts on grassland, flowers here and there
		for t in 90:
			var x := x0 + rng.randf() * D.CHUNK
			var z := z0 + rng.randf() * D.CHUNK
			if D.in_city(Vector2(x, z), -8.0):
				continue
			var gc := Terrain.ground_class(x, z)
			if gc >= 32 and not (gc >= 160 and gc < 224):
				continue
			var h := Terrain.height(x, z)
			if h < 0.8:
				continue
			var kind := "grass" if rng.randf() < 0.85 else "flowers"
			if not inst.has(kind):
				inst[kind] = []
			var s := rng.randf_range(0.8, 1.3)
			inst[kind].append(Transform3D(Basis(Vector3.UP, rng.randf() * TAU).scaled(Vector3(s, s, s)), Vector3(x, h - 0.03, z)))
