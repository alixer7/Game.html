extends Node3D
## Visual test: clay primitives + sky at several times of day.
## Run: godot --path . res://tests/render_test.tscn -- --out=/tmp/shots --hours=8,12,17.8,19.4,23

var sky: SkyRig
var cam: Camera3D

func _ready() -> void:
	sky = SkyRig.new()
	add_child(sky)
	cam = Camera3D.new()
	cam.fov = 60
	add_child(cam)
	cam.look_at_from_position(Vector3(0.0, 2.2, 9.0), Vector3(0, 2.4, 0))
	_build_scene()
	await Assets.wait_textures()
	var out: String = Game.arg("out", "user://shots")
	DirAccess.make_dir_recursive_absolute(out)
	var hours: PackedStringArray = String(Game.arg("hours", "8,12,17.8,19.4,23")).split(",")
	for h in hours:
		sky.override_hour = float(h)
		WorldClock.set_hours(float(h))
		sky.snap()
		for i in 6:
			await get_tree().process_frame
		await RenderingServer.frame_post_draw
		var img := get_viewport().get_texture().get_image()
		img.save_png("%s/render_%s.png" % [out, h])
		print("saved ", h)
	get_tree().quit()

func _build_scene() -> void:
	var cm := ClayMesh.new()
	var sand := Color(0.86, 0.72, 0.53)
	var cream := Color(0.92, 0.84, 0.70)
	var teal := Color(0.22, 0.62, 0.62)
	var wood := Color(0.42, 0.26, 0.15)
	var gold := Color(0.85, 0.65, 0.22)
	# ground slab
	cm.wobble = 0.0
	cm.rounded_box(Vector3(0, -0.25, 0), Vector3(40, 0.5, 40), 0.2, Color(0.80, 0.66, 0.52), 1)
	# house
	cm.wobble = 0.04
	cm.ground_ao = 1.2
	cm.rounded_box(Vector3(-4.0, 2.2, -1.0), Vector3(4.5, 4.4, 4.0), 0.35, sand, 3, Basis.IDENTITY, 0.04)
	cm.rounded_box(Vector3(-4.0, 4.55, -1.0), Vector3(4.8, 0.3, 4.3), 0.12, cream, 2)
	# protruding beams (vigas)
	for i in 4:
		cm.capsule(Vector3(-5.8 + i * 1.2, 4.1, 0.9), Vector3(-5.8 + i * 1.2, 4.1, 1.5), 0.08, 0.08, wood, 6, 2)
	# arched door (extruded)
	var door := PackedVector2Array()
	door.append(Vector2(-0.6, 0)); door.append(Vector2(0.6, 0)); door.append(Vector2(0.6, 1.5))
	for k in 9:
		var a := float(k) / 8.0 * PI
		door.append(Vector2(cos(a) * 0.6, 1.5 + sin(a) * 0.6))
	door.append(Vector2(-0.6, 1.5))
	cm.wobble = 0.0
	cm.extrude(door, 0.12, Color(0.25, 0.48, 0.5), Transform3D(Basis.IDENTITY, Vector3(-4.0, 0.0, 1.02)), 0.03)
	# dome on drum
	cm.wobble = 0.02
	cm.lathe(PackedVector2Array([Vector2(1.6, 0), Vector2(1.6, 0.9), Vector2(1.75, 1.0), Vector2(1.75, 1.15)]), cream, 24, Transform3D(Basis.IDENTITY, Vector3(3.5, 0, -2)))
	var dome := PackedVector2Array()
	for k in 13:
		var t := float(k) / 12.0
		var r := 1.7 * sin(PI * 0.5 + t * PI * 0.62) * (1.0 + 0.18 * sin(t * PI))
		dome.append(Vector2(maxf(r * (1.0 - t * t * 0.9), 0.0), 1.15 + t * 2.3))
	cm.gloss = 0.7
	cm.lathe(dome, teal, 28, Transform3D(Basis.IDENTITY, Vector3(3.5, 0, -2)))
	cm.gloss = 0.9
	cm.lathe(PackedVector2Array([Vector2(0.0, 3.45), Vector2(0.09, 3.5), Vector2(0.05, 3.7), Vector2(0.12, 3.8), Vector2(0.0, 3.95)]), gold, 10, Transform3D(Basis.IDENTITY, Vector3(3.5, 0, -2)))
	cm.gloss = 0.0
	# minaret
	var mp := PackedVector2Array([Vector2(0.75, 0), Vector2(0.75, 0.2), Vector2(0.6, 0.35), Vector2(0.55, 5.0), Vector2(0.8, 5.2), Vector2(0.8, 5.45), Vector2(0.45, 5.55), Vector2(0.42, 7.0), Vector2(0.55, 7.15), Vector2(0.5, 7.25)])
	cm.lathe(mp, cream, 18, Transform3D(Basis.IDENTITY, Vector3(7.5, 0, -5)))
	cm.gloss = 0.7
	cm.lathe(PackedVector2Array([Vector2(0.5, 7.25), Vector2(0.48, 7.6), Vector2(0.3, 8.1), Vector2(0.0, 8.5)]), teal, 18, Transform3D(Basis.IDENTITY, Vector3(7.5, 0, -5)))
	cm.gloss = 0.0
	# palm tree
	var trunk := PackedVector3Array()
	var tr := PackedFloat32Array()
	for k in 9:
		var t := float(k) / 8.0
		trunk.append(Vector3(0.5 + sin(t * 1.8) * 0.6, t * 5.5, 2.5))
		tr.append(lerpf(0.28, 0.17, t) * (1.0 + 0.12 * (k % 2)))
	cm.wobble = 0.0
	cm.tube(trunk, tr, Color(0.55, 0.36, 0.22), 10)
	var top := trunk[trunk.size() - 1]
	for k in 9:
		var ang := float(k) / 9.0 * TAU
		var dir := Vector3(cos(ang), 0.35, sin(ang))
		cm.sway = 0.6
		cm.leaf(top, dir, 2.6, 0.55, 0.38, Color(0.36, 0.6, 0.24), Color(0.55, 0.74, 0.3), 7, 0.28)
	cm.sway = 0.0
	# pots
	var pot := PackedVector2Array([Vector2(0.0, 0.0), Vector2(0.18, 0.0), Vector2(0.3, 0.15), Vector2(0.34, 0.35), Vector2(0.25, 0.6), Vector2(0.16, 0.68), Vector2(0.19, 0.75), Vector2(0.13, 0.76)])
	cm.wobble = 0.006
	for k in 3:
		cm.lathe(pot, Color(0.72, 0.38, 0.24).lightened(k * 0.08), 14, Transform3D(Basis.IDENTITY.scaled(Vector3.ONE * (1.0 + k * 0.25)), Vector3(-1.2 + k * 0.8, 0.0, 2.2)))
	# simple clay figure
	cm.wobble = 0.004
	cm.lathe(PackedVector2Array([Vector2(0.0, 0.0), Vector2(0.32, 0.02), Vector2(0.3, 0.6), Vector2(0.22, 1.2), Vector2(0.2, 1.38), Vector2(0.0, 1.45)]), Color(0.95, 0.93, 0.88), 16, Transform3D(Basis.IDENTITY, Vector3(1.4, 0, 3.4)))
	cm.ellipsoid(Vector3(1.4, 1.62, 3.4), Vector3(0.16, 0.19, 0.17), Color(0.82, 0.6, 0.45), 14, 10)
	cm.ellipsoid(Vector3(1.4, 1.74, 3.4), Vector3(0.18, 0.1, 0.18), Color(0.9, 0.9, 0.88), 14, 8)
	var mi := MeshInstance3D.new()
	mi.mesh = Assets.clay_mesh_to_mesh(cm, true)
	add_child(mi)
	print("verts=", cm.vertex_count(), " tris=", cm.tri_count())
