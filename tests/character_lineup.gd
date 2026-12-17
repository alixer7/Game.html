extends Node3D
## Visual test: a lineup of generated characters (archetypes/roles).
## godot --path . res://tests/character_lineup.tscn -- --out=DIR [--hour=17.5] [--angle=0]

const ROLES := ["hero", "merchant", "citizen_f", "child", "elder", "guard", "bandit", "scholar", "farmer", "noble", "citizen_m", "thief"]

func _ready() -> void:
	var sky := SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "16.5"))
	var ground := MeshInstance3D.new()
	var gm := ClayMesh.new()
	gm.rounded_box(Vector3(0, -0.1, 0), Vector3(30, 0.2, 12), 0.05, Color(0.78, 0.64, 0.5), 1)
	ground.mesh = Assets.clay_mesh_to_mesh(gm)
	add_child(ground)
	var x := -float(ROLES.size() - 1) * 0.55
	var t0 := Time.get_ticks_msec()
	var total_v := 0
	for i in ROLES.size():
		var look := CharacterLooks.make(ROLES[i], 1000 + i * 17)
		var rig := HumanoidRig.make(look.body)
		var holder := Node3D.new()
		holder.position = Vector3(x + i * 1.1, 0, 0)
		holder.rotation.y = deg_to_rad(float(Game.arg("angle", "0")))
		add_child(holder)
		var sk := rig.build_skeleton()
		holder.add_child(sk)
		var mi := MeshInstance3D.new()
		mi.mesh = HumanoidBuilder.build(rig, look, int(Game.arg("lod", "0")))
		total_v += mi.mesh.surface_get_array_len(0)
		mi.skin = rig.build_skin()
		sk.add_child(mi)
		mi.skeleton = NodePath("..")
	print("built %d characters in %d ms, avg verts %d" % [ROLES.size(), Time.get_ticks_msec() - t0, total_v / ROLES.size()])
	var cam := Camera3D.new()
	cam.fov = 40
	add_child(cam)
	var dist := float(Game.arg("dist", "9.5"))
	var side := -1.0 if Game.arg("back", "") == "" else 1.0
	var focus := int(Game.arg("focus", "-1"))
	var tx := 0.0 if focus < 0 else x + focus * 1.1
	var ty := float(Game.arg("ty", "0.95"))
	cam.fov = float(Game.arg("fov", "40"))
	cam.look_at_from_position(Vector3(tx, ty + 0.45 * dist / 9.5, dist * side), Vector3(tx, ty, 0))
	if Game.arg("noshadow", "") != "":
		sky.shadows_allowed = false
	if Game.arg("nobump", "") != "":
		Assets.mat_clay.set_shader_parameter("bump_fine", 0.0)
		Assets.mat_clay.set_shader_parameter("bump_coarse", 0.0)
	sky.snap()
	await Assets.wait_textures()
	for i in 4:
		await get_tree().process_frame
	await RenderingServer.frame_post_draw
	var out: String = Game.arg("out", "user://")
	get_viewport().get_texture().get_image().save_png(out + "/lineup.png")
	print("saved")
	get_tree().quit()
