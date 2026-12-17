extends Node3D
## Visual test: a grid of the hero frozen at given animation frames.
## godot --path . res://tests/pose_sheet.tscn -- --out=DIR --poses=atk_l1@0,atk_l1@0.13,... [--cols=6] [--yaw=30] [--name=sheet]

func _ready() -> void:
	var sky := SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "15.5"))
	var lib := HumanoidAnims.library()
	var poses: PackedStringArray = Game.arg("poses", "idle@0,guard_idle@0,atk_l1@0.13,atk_l1@0.25,atk_l1@0.36,walk@0").split(",")
	var cols := int(Game.arg("cols", "6"))
	var spacing := float(Game.arg("spacing", "1.7"))
	var rows := int(ceil(float(poses.size()) / cols))
	var ground := MeshInstance3D.new()
	var gm := ClayMesh.new()
	gm.rounded_box(Vector3(0, -0.1, 0), Vector3(40, 0.2, 40), 0.05, Color(0.78, 0.66, 0.52), 1)
	ground.mesh = Assets.clay_mesh_to_mesh(gm)
	add_child(ground)
	var look := CharacterLooks.make(Game.arg("role", "hero"), 7)
	var rig := HumanoidRig.make(look.body)
	var mesh := HumanoidBuilder.build(rig, look, 0)
	var skin := rig.build_skin()
	var yaw := deg_to_rad(float(Game.arg("yaw", "30")))
	for i in poses.size():
		var parts := poses[i].split("@")
		var holder := Node3D.new()
		var cx := (i % cols - (cols - 1) * 0.5) * spacing
		var cz := (i / cols - (rows - 1) * 0.5) * spacing * 1.25
		holder.position = Vector3(cx, 0, cz)
		holder.rotation.y = yaw
		add_child(holder)
		var sk := rig.build_skeleton()
		holder.add_child(sk)
		var mi := MeshInstance3D.new()
		mi.mesh = mesh
		mi.skin = skin
		sk.add_child(mi)
		mi.skeleton = NodePath("..")
		var ba := BoneAttachment3D.new()
		ba.bone_name = "hand_R"
		sk.add_child(ba)
		var sw := MeshInstance3D.new()
		sw.mesh = WeaponBuilder.sword("saif")
		sw.position = Vector3(0, -0.45 * rig.lengths.hand, -0.006)
		ba.add_child(sw)
		var ap := AnimationPlayer.new()
		holder.add_child(ap)
		ap.add_animation_library("", lib)
		var an := parts[0]
		if lib.has_animation(an):
			ap.play(an)
			ap.seek(float(parts[1]) if parts.size() > 1 else 0.0, true)
			ap.pause()
		else:
			push_warning("missing animation " + an)
		var lbl := Label3D.new()
		lbl.text = poses[i]
		lbl.font_size = 40
		lbl.pixel_size = 0.004
		lbl.position = Vector3(cx, 2.15, cz)
		lbl.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		lbl.modulate = Color(0.25, 0.12, 0.05)
		add_child(lbl)
	var cam := Camera3D.new()
	cam.fov = float(Game.arg("fov", "38"))
	add_child(cam)
	var w := cols * spacing
	var d := float(Game.arg("dist", str(w * 1.05 + 2.0)))
	var el := deg_to_rad(float(Game.arg("elev", "22")))
	var cam_yaw := deg_to_rad(float(Game.arg("camyaw", "0")))
	var target := Vector3(0, 0.9, 0)
	cam.look_at_from_position(target + Vector3(sin(cam_yaw) * cos(el), sin(el), -cos(cam_yaw) * cos(el)) * d, target)
	sky.snap()
	await Assets.wait_textures()
	for i in 4:
		await get_tree().process_frame
	await RenderingServer.frame_post_draw
	var out: String = Game.arg("out", "user://")
	get_viewport().get_texture().get_image().save_png(out + "/" + Game.arg("name", "sheet") + ".png")
	print("saved")
	get_tree().quit()
