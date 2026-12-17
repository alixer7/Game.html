class_name PropKit
extends RefCounted
## Instanced props (MultiMesh-friendly): vegetation, street furniture, clutter.
## mesh(kind, lod) builds once and caches in Assets (thread-safe).

const KINDS := ["palm", "palm_tall", "tree_round", "tree_orange", "tree_olive", "cypress", "bush", "bush_flower",
	"rock", "rock_big", "pot_plant", "jar", "jars", "crate", "crates", "barrel", "laundry", "well", "fountain",
	"fountain_small", "lamp_post", "bench", "grass", "reeds", "flowers"]

## Shadow casting per kind (small clutter casts none)
const SHADOW := {"palm": true, "palm_tall": true, "tree_round": true, "tree_orange": true, "tree_olive": true, "cypress": true,
	"rock_big": true, "well": true, "fountain": true, "lamp_post": true, "laundry": true}

## Visibility range end (m) per kind at LOD0
const RANGE := {"grass": 45.0, "flowers": 55.0, "reeds": 70.0, "jar": 60.0, "jars": 70.0, "pot_plant": 70.0, "crate": 70.0, "crates": 80.0,
	"barrel": 70.0, "bench": 80.0, "laundry": 90.0, "bush": 110.0, "bush_flower": 110.0, "rock": 120.0}

static func mesh(kind: String, lod := 0) -> Mesh:
	var key := "prop:%s:%d" % [kind, lod]
	if Assets.has_mesh(key) and Assets._mesh_cache.has(key):
		return Assets.get_mesh(key)
	var m := _build(kind, lod)
	Assets.put_mesh(key, m)
	return m

static func _build(kind: String, lod: int) -> ArrayMesh:
	var cm := ClayMesh.new()
	var wm := ClayMesh.new()   # water surfaces (second surface)
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(kind) & 0x7fffffff
	match kind:
		"palm":
			BuildingKit.palm(cm, Vector3.ZERO, 7.0, rng, lod)
		"palm_tall":
			BuildingKit.palm(cm, Vector3.ZERO, 10.0, rng, lod)
		"tree_round":
			BuildingKit.tree(cm, Vector3.ZERO, 5.0, rng, lod, "round")
		"tree_orange":
			BuildingKit.tree(cm, Vector3.ZERO, 4.2, rng, lod, "orange")
		"tree_olive":
			BuildingKit.tree(cm, Vector3.ZERO, 4.0, rng, lod, "olive")
		"cypress":
			BuildingKit.tree(cm, Vector3.ZERO, 7.5, rng, lod, "cypress")
		"bush":
			BuildingKit.bush(cm, Vector3.ZERO, 1.1, rng, lod, false)
		"bush_flower":
			BuildingKit.bush(cm, Vector3.ZERO, 1.0, rng, lod, true)
		"rock":
			BuildingKit.rock(cm, Vector3.ZERO, 0.8, rng, lod)
		"rock_big":
			BuildingKit.rock(cm, Vector3.ZERO, 2.4, rng, lod)
		"pot_plant":
			BuildingKit.plant_pot(cm, Vector3.ZERO, 1.2, rng)
		"jar":
			BuildingKit.jar(cm, Vector3.ZERO, 1.3, Color(0.74, 0.45, 0.3))
		"jars":
			BuildingKit.jar(cm, Vector3(-0.3, 0, 0), 1.4, Color(0.74, 0.45, 0.3))
			BuildingKit.jar(cm, Vector3(0.32, 0, 0.1), 1.1, Color(0.82, 0.62, 0.45))
			BuildingKit.jar(cm, Vector3(0.0, 0, 0.45), 0.9, Color(0.3, 0.52, 0.56))
		"crate":
			_crate(cm, Vector3(0, 0.3, 0), 0.6)
		"crates":
			_crate(cm, Vector3(0, 0.35, 0), 0.7)
			_crate(cm, Vector3(0.72, 0.3, 0.1), 0.6)
			_crate(cm, Vector3(0.3, 0.98, 0.05), 0.6, 0.3)
		"barrel":
			var prof := PackedVector2Array([Vector2(0.0, 0.0), Vector2(0.28, 0.0), Vector2(0.34, 0.45), Vector2(0.28, 0.9), Vector2(0.0, 0.9)])
			var cols := PackedColorArray([BuildingKit.WOOD, BuildingKit.WOOD, BuildingKit.WOOD.lightened(0.1), BuildingKit.WOOD, BuildingKit.WOOD])
			cm.lathe(prof, BuildingKit.WOOD, 10, Transform3D.IDENTITY, cols)
			for y: float in [0.18, 0.72]:
				cm.torus(Vector3(0, y, 0), 0.32, 0.025, BuildingKit.WOOD_DARK, 12, 3)
		"laundry":
			BuildingKit.laundry(cm, Vector3(-1.4, 0, 0), Vector3(1.4, 0, 0.2), rng)
		"well":
			_well(cm, wm, lod)
		"fountain":
			_fountain(cm, wm, 3.0, lod)
		"fountain_small":
			_fountain(cm, wm, 1.5, lod)
		"lamp_post":
			_lamp(cm, lod)
		"bench":
			cm.rounded_box(Vector3(0, 0.42, 0), Vector3(1.8, 0.12, 0.5), 0.05, BuildingKit.WOOD, 1)
			for s: float in [-0.75, 0.75]:
				cm.rounded_box(Vector3(s, 0.2, 0), Vector3(0.14, 0.4, 0.45), 0.04, BuildingKit.STONE, 1)
		"grass":
			_grass(cm, rng, Color(0.42, 0.6, 0.3), 7, 0.55)
		"reeds":
			_grass(cm, rng, Color(0.45, 0.55, 0.3), 9, 1.4)
		"flowers":
			_grass(cm, rng, Color(0.4, 0.6, 0.3), 5, 0.4)
			for k in 5:
				var a := rng.randf() * TAU
				var fl := [Color(0.92, 0.3, 0.45), Color(0.95, 0.82, 0.3), Color(0.95, 0.95, 0.9), Color(0.6, 0.4, 0.85)][k % 4] as Color
				cm.sphere(Vector3(cos(a) * 0.18, 0.42, sin(a) * 0.18), 0.06, fl, 5, 3)
		_:
			cm.rounded_box(Vector3(0, 0.5, 0), Vector3(1, 1, 1), 0.1, Color.MAGENTA, 1)
	var m := cm.commit()
	if m.get_surface_count() > 0:
		m.surface_set_material(0, Assets.mat_clay)
	if not wm.is_empty():
		wm.commit(m)
		m.surface_set_material(m.get_surface_count() - 1, Assets.mat_water_still)
	return m

static func _crate(cm: ClayMesh, c: Vector3, s: float, yaw := 0.0) -> void:
	var b := Basis(Vector3.UP, yaw)
	cm.rounded_box(c, Vector3(s, s, s), 0.03, BuildingKit.WOOD.lightened(0.08), 1, b)
	for k in 3:
		var y := c.y - s * 0.32 + k * s * 0.32
		cm.cube(c + b * Vector3(0, y - c.y, s * 0.505), Vector3(s * 0.96, 0.03, 0.02), BuildingKit.WOOD_DARK, b)
		cm.cube(c + b * Vector3(0, y - c.y, -s * 0.505), Vector3(s * 0.96, 0.03, 0.02), BuildingKit.WOOD_DARK, b)

static func _well(cm: ClayMesh, wm: ClayMesh, lod: int) -> void:
	var stone := BuildingKit.STONE
	var prof := PackedVector2Array([Vector2(0.95, 0.0), Vector2(0.95, 0.85), Vector2(0.75, 0.92), Vector2(0.7, 0.3)])
	cm.lathe(prof, stone, 14, Transform3D.IDENTITY)
	wm.disc(Vector3(0, 0.35, 0), 0.72, Color(0.15, 0.35, 0.4), Basis.IDENTITY, false, 12)
	if lod == 0:
		for s: float in [-1.0, 1.0]:
			cm.capsule(Vector3(s * 0.8, 0.8, 0), Vector3(s * 0.8, 2.1, 0), 0.07, 0.06, BuildingKit.WOOD, 6, 1)
		cm.capsule(Vector3(-0.85, 1.95, 0), Vector3(0.85, 1.95, 0), 0.05, 0.05, BuildingKit.WOOD, 6, 1)
		cm.capsule(Vector3(0, 1.95, 0), Vector3(0, 1.3, 0), 0.01, 0.01, Color(0.8, 0.75, 0.6), 4, 1)
		var bucket := PackedVector2Array([Vector2(0, 1.05), Vector2(0.13, 1.05), Vector2(0.15, 1.3), Vector2(0.0, 1.3)])
		cm.lathe(bucket, BuildingKit.WOOD, 8)

static func _fountain(cm: ClayMesh, wm: ClayMesh, r: float, lod: int) -> void:
	BuildingKit.fountain(cm, Vector3.ZERO, r, lod)
	wm.gloss = 1.0
	wm.disc(Vector3(0, 0.48, 0), r - 0.28, Color(0.2, 0.55, 0.6), Basis.IDENTITY, false, 16)
	if lod == 0 and r > 2.0:
		# upper bowl water
		wm.disc(Vector3(0, 1.38, 0), 0.52, Color(0.25, 0.6, 0.65), Basis.IDENTITY, false, 10)

static func _lamp(cm: ClayMesh, lod: int) -> void:
	var iron := Color(0.2, 0.17, 0.15)
	cm.rounded_box(Vector3(0, 0.25, 0), Vector3(0.42, 0.5, 0.42), 0.06, BuildingKit.STONE, 1)
	cm.capsule(Vector3(0, 0.4, 0), Vector3(0, 3.0, 0), 0.07, 0.05, iron, 6, 1)
	cm.capsule(Vector3(0, 2.9, 0), Vector3(0.45, 3.05, 0), 0.03, 0.03, iron, 4, 1)
	# lantern
	var lc := Vector3(0.45, 2.7, 0)
	cm.rounded_box(lc + Vector3(0, 0.22, 0), Vector3(0.26, 0.06, 0.26), 0.02, iron, 1)
	cm.glow = 1.0
	cm.ellipsoid(lc, Vector3(0.12, 0.17, 0.12), Color(1.0, 0.78, 0.4), 8, 5)
	cm.glow = 0.0
	cm.rounded_box(lc + Vector3(0, -0.2, 0), Vector3(0.2, 0.05, 0.2), 0.02, iron, 1)
	if lod == 0:
		for k in 4:
			var a := TAU * k / 4.0 + PI * 0.25
			cm.capsule(lc + Vector3(cos(a) * 0.12, -0.18, sin(a) * 0.12), lc + Vector3(cos(a) * 0.12, 0.2, sin(a) * 0.12), 0.012, 0.012, iron, 4, 1)

static func _grass(cm: ClayMesh, rng: RandomNumberGenerator, col: Color, n: int, h: float) -> void:
	cm.sway = 1.0
	for k in n:
		var a := rng.randf() * TAU
		var r := rng.randf() * 0.25
		var base := Vector3(cos(a) * r, 0, sin(a) * r)
		var dir := (Vector3(cos(a) * 0.35, 1.0, sin(a) * 0.35)).normalized()
		cm.leaf(base, dir, h * rng.randf_range(0.7, 1.1), 0.09, 0.25, col.darkened(0.15), col.lightened(0.15), 2, 0.35, Vector3.ZERO, 3, false)
	cm.sway = 0.0
