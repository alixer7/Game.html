extends Node3D
## Visual check of the architecture / vegetation kit.
##   tools/shot.sh res://tests/kit_gallery.tscn --out=DIR [--hour=16.5] [--views=houses,fort,mosque,veg] [--lod=0]

var sky: SkyRig
var cam: Camera3D
var _stats := []

const VIEWS := {
	"houses": [Vector3(-9.0, 4.2, -17.0), Vector3(3.0, 3.6, 0.0)],
	"street": [Vector3(-14.0, 1.7, -4.5), Vector3(10.0, 3.0, -1.0)],
	"fort": [Vector3(-26.0, 6.0, 62.0), Vector3(0.0, 8.0, 40.0)],
	"mosque": [Vector3(52.0, 7.0, -14.0), Vector3(60.0, 9.0, 14.0)],
	"veg": [Vector3(-48.0, 3.0, -14.0), Vector3(-48.0, 3.0, 4.0)],
}

func _ready() -> void:
	sky = SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "16.5"))
	cam = Camera3D.new()
	cam.fov = 60
	cam.far = 2000
	add_child(cam)
	var lod := int(Game.arg("lod", "0"))
	_ground()
	_houses(lod)
	_fort(lod)
	_mosque(lod)
	_veg(lod)
	for s in _stats:
		print(s)
	await Assets.wait_textures()
	var out: String = Game.arg("out", "user://shots")
	DirAccess.make_dir_recursive_absolute(out)
	var views: PackedStringArray = String(Game.arg("views", "houses,street,fort,mosque,veg")).split(",")
	sky.snap()
	for v in views:
		var vv: Array = VIEWS[v]
		cam.look_at_from_position(vv[0], vv[1])
		for i in 5:
			await get_tree().process_frame
		await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png("%s/kit_%s.png" % [out, v])
		print("saved ", v)
	get_tree().quit()

func _add(cm: ClayMesh, label: String) -> void:
	_stats.append("%s: %d verts, %d tris" % [label, cm.vertex_count(), cm.tri_count()])
	var mi := MeshInstance3D.new()
	mi.mesh = Assets.clay_mesh_to_mesh(cm)
	add_child(mi)

func _ground() -> void:
	var cm := ClayMesh.new()
	cm.rounded_box(Vector3(0, -0.5, 20), Vector3(220, 1.0, 160), 0.2, Color(0.84, 0.72, 0.56), 1)
	# paved street
	cm.cube(Vector3(0, 0.01, -3.5), Vector3(60, 0.04, 5.0), Color(0.78, 0.68, 0.56))
	_add(cm, "ground")

func _houses(lod: int) -> void:
	var specs := [
		{w = 7.0, d = 6.0, h = 6.6, floors = 2, balcony = 1, beams = true, roof_props = true},
		{w = 5.0, d = 5.0, h = 3.6, floors = 1, awning = true, roof_props = true},
		{w = 8.0, d = 7.0, h = 9.8, floors = 3, upper = true, dome = true, balcony = 1},
		{w = 6.0, d = 6.5, h = 6.6, floors = 2, stairs = true, crenel = true, roof_props = true},
		{w = 6.5, d = 5.5, h = 6.6, floors = 2, painted_door = true, roof_props = true, beams = true},
		{w = 5.5, d = 6.0, h = 4.0, floors = 1, dome = true, awning = true},
	]
	var x := -18.0
	for i in specs.size():
		var spec: Dictionary = specs[i]
		spec.seed = 11 + i * 7
		spec.col = BuildingKit.WALL_COLS[i % BuildingKit.WALL_COLS.size()]
		spec.trim = BuildingKit.TRIM_COLS[i % BuildingKit.TRIM_COLS.size()]
		var cm := ClayMesh.new()
		var w: float = spec.w
		var old := cm.push(Transform3D(Basis.IDENTITY, Vector3(x + w * 0.5, 0, spec.d * 0.5)))
		BuildingKit.house(cm, spec, lod)
		cm.pop(old)
		_add(cm, "house%d" % i)
		var cm1 := ClayMesh.new()
		BuildingKit.house(cm1, spec, 1)
		_stats.append("  lod1: %d verts" % cm1.vertex_count())
		x += w + 0.4

func _fort(lod: int) -> void:
	var cm := ClayMesh.new()
	var a := Vector3(-40, 0, 40)
	var b := Vector3(-12, 0, 40)
	BuildingKit.wall_segment(cm, a, b, 9.0, lod)
	BuildingKit.wall_segment(cm, Vector3(12, 0, 40), Vector3(40, 0, 40), 9.0, lod)
	BuildingKit.tower(cm, a, 3.8, 13.0, lod)
	BuildingKit.tower(cm, Vector3(40, 0, 40), 3.8, 13.0, lod, Color(0.86, 0.72, 0.55), "dome")
	BuildingKit.gate(cm, Transform3D(Basis.IDENTITY, Vector3(0, 0, 40)), lod)
	_add(cm, "fort")

func _mosque(lod: int) -> void:
	var cm := ClayMesh.new()
	var white := Color(0.95, 0.92, 0.85)
	var c := Vector3(60, 0, 20)
	cm.rounded_box(c + Vector3(0, 4.5, 0), Vector3(16, 9, 16), 0.3, white, 2)
	BuildingKit.dome(cm, c + Vector3(0, 9, 0), 6.0, BuildingKit.TILE, lod, 2.4, white, true, 0.15)
	BuildingKit.minaret(cm, c + Vector3(-11, 0, -6), 30.0, lod, white)
	BuildingKit.minaret(cm, c + Vector3(11, 0, -6), 30.0, lod, white)
	BuildingKit.arcade(cm, Transform3D(Basis.IDENTITY, c + Vector3(0, 0, -11.5)), 16.0, 5.0, 4.0, lod, white)
	BuildingKit.fountain(cm, c + Vector3(0, 0, -20), 2.6, lod)
	_add(cm, "mosque")

func _veg(lod: int) -> void:
	var cm := ClayMesh.new()
	var rng := RandomNumberGenerator.new()
	rng.seed = 5
	for i in 4:
		BuildingKit.palm(cm, Vector3(-56 + i * 5.0, 0, 6 + (i % 2) * 3.0), rng.randf_range(6.0, 8.5), rng, lod)
	BuildingKit.tree(cm, Vector3(-42, 0, 6), 5.0, rng, lod, "round")
	BuildingKit.tree(cm, Vector3(-38, 0, 8), 7.0, rng, lod, "cypress")
	BuildingKit.tree(cm, Vector3(-34, 0, 6), 4.5, rng, lod, "olive")
	BuildingKit.tree(cm, Vector3(-46, 0, 0), 4.0, rng, lod, "orange")
	for i in 6:
		BuildingKit.bush(cm, Vector3(-54 + i * 2.2, 0, 1.5), rng.randf_range(0.8, 1.3), rng, lod, i % 2 == 0)
	for i in 4:
		BuildingKit.rock(cm, Vector3(-58 + i * 3.0, 0, -2.0), rng.randf_range(0.5, 1.6), rng, lod)
	for i in 5:
		BuildingKit.plant_pot(cm, Vector3(-50 + i * 1.0, 0, -4.0), 1.0, rng)
		BuildingKit.jar(cm, Vector3(-50 + i * 1.0, 0, -5.5), 1.2, Color(0.75, 0.45, 0.3))
	_add(cm, "veg")
