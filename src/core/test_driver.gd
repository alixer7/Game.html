class_name TestDriver
extends Node
## Scripted input for automated gameplay tests and screenshots. Drives the
## player through the same intents as real input (Player.bot).
##   --auto="0.5:move=0,-1;1.5:press=attack_light;2:shot=a;9:quit" --out=DIR
## Commands: move=x,y  sprint=0/1  block=0/1  press=<action>  yaw=<deg>  pitch=<deg>
##   dist=<m>  tp=x,z  face=x,z  shot=<name>  frames=<name>,<count>,<interval>
##   hour=<h>  log=<tag>  call=<method>[,arg]  quit

signal command(cmd: String, arg: String)

var player: Player
var cam: CameraRig
var out_dir := ""
var t := 0.0
var _cmds: Array = []
var _frames := []
var extra_log: Callable

func setup(p: Player, c: CameraRig, script: String, out: String) -> void:
	player = p
	cam = c
	out_dir = out
	if out_dir != "":
		DirAccess.make_dir_recursive_absolute(out_dir)
	for part in script.split(";"):
		var tc := part.split(":", true, 1)
		if tc.size() < 2:
			continue
		var kv := tc[1].split("=", true, 1)
		_cmds.append([float(tc[0]), kv[0], kv[1] if kv.size() > 1 else ""])
	_cmds.sort_custom(func(a: Array, b: Array) -> bool: return a[0] < b[0])
	if not _cmds.is_empty():
		player.bot = {"move": Vector2.ZERO, "press": []}

func _physics_process(dt: float) -> void:
	if player == null:
		return
	t += dt
	while not _cmds.is_empty() and _cmds[0][0] <= t:
		var c: Array = _cmds.pop_front()
		_exec(c[1], c[2])
	if not _frames.is_empty() and t >= float(_frames[3]):
		_shot("%s_%02d" % [_frames[0], _frames[4]])
		_frames[4] = int(_frames[4]) + 1
		_frames[3] = float(_frames[3]) + float(_frames[2])
		_frames[1] = int(_frames[1]) - 1
		if int(_frames[1]) <= 0:
			_frames = []

func _exec(cmd: String, arg: String) -> void:
	var p := arg.split(",")
	match cmd:
		"move":
			player.bot["move"] = Vector2(float(p[0]), float(p[1]))
		"sprint":
			player.bot["sprint"] = arg == "1"
		"block":
			player.bot["block"] = arg == "1"
		"press":
			(player.bot["press"] as Array).append(arg)
		"yaw":
			cam.yaw = deg_to_rad(float(arg))
		"pitch":
			cam.pitch = deg_to_rad(float(arg))
		"dist":
			cam.distance = float(arg)
		"tp":
			var x := float(p[0])
			var z := float(p[1])
			player.global_position = Vector3(x, Terrain.height(x, z) + 1.5, z)
			player.velocity = Vector3.ZERO
		"face":
			player.face_instant(Vector3(float(p[0]), 0, float(p[1])).normalized())
		"hour":
			WorldClock.set_hours(float(arg))
		"shot":
			_shot(arg)
		"frames":
			_frames = [p[0], int(p[1]), float(p[2]), t, 0]
		"log":
			_log_state(arg)
		"quit":
			get_tree().quit()
		_:
			command.emit(cmd, arg)

func _log_state(tag: String) -> void:
	var s := "[state %s t=%.2f] player %s hp %.0f st %.0f pos %s fps %d draws %d prims %d" % [tag, t, Fighter.S.keys()[player.state], player.hp, player.stamina,
		player.global_position, Engine.get_frames_per_second(), Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME),
		Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)]
	if extra_log.is_valid():
		s += " " + str(extra_log.call())
	print(s)

func _shot(shot_name: String) -> void:
	if out_dir == "":
		return
	await RenderingServer.frame_post_draw
	get_viewport().get_texture().get_image().save_png(out_dir.path_join(shot_name + ".png"))
	print("[shot] ", shot_name)
