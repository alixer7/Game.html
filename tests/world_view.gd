extends Node3D
## World visual / streaming test. Flies a camera through viewpoints, waits for the
## streamer to settle, saves screenshots and prints render statistics.
##   tools/shot.sh res://tests/world_view.tscn --out=DIR [--views=a,b] [--hour=16]

var sky: SkyRig
var cam: Camera3D
var streamer: WorldStreamer
var focus: Node3D

var VIEWS := {
	"gate_s": [Vector3(0, 12, 300), Vector3(0, 14, 200)],
	"avenue": [Vector3(-2, 11, 150), Vector3(-4, 10, 60)],
	"bazaar": [Vector3(-70, 22, 120), Vector3(-70, 8, 73)],
	"mosque": [Vector3(-60, 20, 30), Vector3(-60, 16, -60)],
	"citadel": [Vector3(30, 26, -100), Vector3(-4, 20, -213)],
	"falls": [Vector3(150, 16, -170), Vector3(162, 16, -232)],
	"canal": [Vector3(122, 13, 110), Vector3(132, 8, 40)],
	"oasis": [Vector3(-640, 22, 160), Vector3(-700, 6, 110)],
	"village": [Vector3(600, 20, -20), Vector3(560, 8, -70)],
	"camp": [Vector3(820, 30, -310), Vector3(860, 10, -380)],
	"mountains": [Vector3(-60, 40, -330), Vector3(-200, 60, -700)],
	"lighthouse": [Vector3(150, 16, 470), Vector3(208, 10, 538)],
	"rooftops": [Vector3(-180, 30, -20), Vector3(-120, 10, -80)],
	"overview": [Vector3(250, 160, 420), Vector3(0, 0, -40)],
	"harbour": [Vector3(80, 20, 520), Vector3(0, 6, 430)],
	"street": [Vector3(-150, 9.7, 60), Vector3(-130, 10, 60)],
}

func _ready() -> void:
	sky = SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "16.0"))
	cam = Camera3D.new()
	cam.fov = 62
	cam.far = 3000
	add_child(cam)
	focus = Node3D.new()
	add_child(focus)
	var t0 := Time.get_ticks_msec()
	Terrain.load_maps()
	var t1 := Time.get_ticks_msec()
	var layout := CityLayout.new()
	layout.generate()
	var t2 := Time.get_ticks_msec()
	print("maps %d ms, layout %d ms: %d buildings, %d props, %d chunks" % [t1 - t0, t2 - t1, layout.buildings.size(), layout.props.size(), layout.chunks.size()])
	streamer = WorldStreamer.new()
	streamer.focus = focus
	add_child(streamer)
	streamer.max_tasks = 6
	streamer.budget_ms = 50.0
	streamer.setup(layout)
	print("streamer setup %d ms" % (Time.get_ticks_msec() - t2))
	await Assets.wait_textures()
	var out: String = Game.arg("out", "user://shots")
	DirAccess.make_dir_recursive_absolute(out)
	var views: PackedStringArray = String(Game.arg("views", "avenue,bazaar,mosque,citadel,falls,canal,rooftops,overview")).split(",")
	sky.snap()
	var custom: String = Game.arg("cam", "")
	if custom != "":
		var f := custom.split_floats(",")
		VIEWS["custom"] = [Vector3(f[0], f[1], f[2]), Vector3(f[3], f[4], f[5])]
		views = PackedStringArray(["custom"])
	for v in views:
		var vv: Array = VIEWS[v]
		cam.look_at_from_position(vv[0], vv[1])
		focus.global_position = vv[0]
		var ts := Time.get_ticks_msec()
		await get_tree().process_frame
		while not streamer.is_settled() and Time.get_ticks_msec() - ts < 90000:
			await get_tree().process_frame
		for i in 4:
			await get_tree().process_frame
		await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png("%s/world_%s.png" % [out, v])
		var dc := Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)
		var prim := Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)
		var objs := Performance.get_monitor(Performance.RENDER_TOTAL_OBJECTS_IN_FRAME)
		print("view %s: settle %d ms, chunks %d, draws %d, prims %d, objects %d, avg build %.1f ms" % [v, Time.get_ticks_msec() - ts, streamer.chunks.size(), dc, prim, objs, streamer.stats.build_ms / maxf(streamer.stats.built, 1)])
	print("static mem %.1f MB, video mem %.1f MB" % [Performance.get_monitor(Performance.MEMORY_STATIC) / 1048576.0, Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0])
	get_tree().quit()
