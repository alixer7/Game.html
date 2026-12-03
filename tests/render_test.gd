extends SceneTree
## Renders a few frames of footballers + ball on the pitch and saves screenshots.
##   tools/render.sh res://tests/render_test.gd [out_prefix]

var root3d: Node3D
var players: Array = []
var ball: Ball
var cam: Camera3D
var t := 0.0

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var prefix: String = args[0] if args.size() > 0 else "res://tests/results/render"
	root3d = Node3D.new()
	root.add_child(root3d)
	var st := Stadium.new()
	root3d.add_child(st)
	st.build(false, 1)
	ball = Ball.make()
	root3d.add_child(ball)
	var kits := [
		{"shirt_a": Color(0.85, 0.08, 0.1), "shirt_b": Color(0.6, 0.02, 0.05), "sleeve_col": Color(0.85, 0.08, 0.1), "shorts_a": Color(0.95, 0.95, 0.95), "shorts_b": Color(0.85, 0.08, 0.1), "socks_a": Color(0.85, 0.08, 0.1), "socks_b": Color(0.95, 0.95, 0.95), "trim_col": Color(0.95, 0.95, 0.95), "boots_col": Color(0.1, 0.1, 0.1), "number_fill": Color(1, 1, 1), "number_outline": Color(0.3, 0, 0), "stripes": 0.0},
		{"shirt_a": Color(0.95, 0.95, 0.95), "shirt_b": Color(0.05, 0.1, 0.35), "sleeve_col": Color(0.05, 0.1, 0.35), "shorts_a": Color(0.05, 0.1, 0.35), "shorts_b": Color(0.95, 0.95, 0.95), "socks_a": Color(0.95, 0.95, 0.95), "socks_b": Color(0.05, 0.1, 0.35), "trim_col": Color(0.9, 0.7, 0.1), "boots_col": Color(0.95, 0.4, 0.05), "number_fill": Color(0.05, 0.1, 0.35), "number_outline": Color(0.9, 0.7, 0.1), "stripes": 1.0, "sock_hoops": 1.0},
	]
	for i in 6:
		var p := Footballer.new()
		root3d.add_child(p)
		var data := {"role": "CM", "number": [7, 10, 9, 23, 4, 11][i], "name": "P%d" % i, "head": "A" if i % 2 == 0 else "B", "stats": {"pace": 80}}
		p.setup(i % 2, i, data, kits[i % 2], ball, null)
		p.teleport(Vector3(-6.0 + i * 2.4, 0, -2.0 + (i % 3)), PI * 0.5 if i % 2 == 0 else -PI * 0.5)
		players.append(p)
	ball.place(Vector3(0.0, 0.11, 0.0))
	cam = Camera3D.new()
	root3d.add_child(cam)
	cam.fov = 38.0
	var c0 := Vector3(0.0, 4.5, -14.0)
	cam.transform = Transform3D(Basis.looking_at(Vector3(0.0, 0.9, 0.0) - c0), c0)
	cam.current = true
	await process_frame
	# simulate: players run in different patterns, then screenshots
	var dt := 1.0 / 60.0
	for frame in 240:
		t += dt
		for i in players.size():
			var p: Footballer = players[i]
			var spd: float = [0.0, 1.0, 2.5, 4.6, 6.5, 3.2][i]
			var dir := Vector3(cos(t * 0.6 + i), 0.0, sin(t * 0.6 + i))
			if i == 0:
				p.set_move(Vector3.ZERO, 0.0)
			else:
				p.set_move(dir, spd, spd > 5.0)
			p.physics_tick(dt)
		ball.step(dt)
		if frame % 60 == 59:
			await process_frame
			await RenderingServer.frame_post_draw
			var img := root.get_texture().get_image()
			var path := "%s_%d.png" % [prefix, frame / 60]
			img.save_png(ProjectSettings.globalize_path(path))
			print("saved ", path)
	# close-up of player kit / number from behind
	var p0: Footballer = players[1]
	var cp := p0.position + p0.forward() * -3.2 + Vector3(0, 1.4, 0)
	cam.transform = Transform3D(Basis.looking_at(p0.position + Vector3(0, 1.1, 0) - cp), cp)
	cam.fov = 40.0
	for k in 3:
		await process_frame
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(prefix + "_closeup.png"))
	print("saved closeup")
	quit()
