extends Node3D
## Combat / movement sandbox with a scripted test driver.
##   godot --path . res://tests/sandbox.tscn -- --enemies=2 --ai=1 --auto="0.5:move=0,-1;1.5:press=attack_light;2:shot=a" --out=DIR
## Commands (time:cmd=arg, separated by ';'):
##   move=x,y  sprint=0/1  block=0/1  press=<action>  yaw=<deg>  pitch=<deg>
##   shot=<name>  frames=<name>,<count>,<interval>  quit
##   etime=<h>  (set world hour)  tp=x,z  face=x,z (instant player facing)

var player: Player
var cam: CameraRig
var enemies: Array[Fighter] = []
var _cmds: Array = []
var _t := 0.0
var _out := ""
var _frames := []      # [name, remaining, interval, next_t, index]
var _log := []

func _ready() -> void:
	var sky := SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "15.5"))
	_build_ground()
	add_child(CombatFX.new())
	player = Player.new()
	player.name = "Player"
	player.position = Vector3(0, 0.05, 0)
	add_child(player)
	var tr := SwordTrail.new()
	tr.fighter = player
	add_child(tr)
	player.debug = Game.arg("dbg") != null
	cam = CameraRig.new()
	add_child(cam)
	cam.set_follow(player)
	player.cam = cam
	cam.yaw = 0.0
	var hud := Hud.new()
	hud.name = "Hud"
	add_child(hud)
	var tc := TouchControls.new()
	tc.name = "TouchControls"
	add_child(tc)
	var n := int(Game.arg("enemies", "1"))
	var roles: PackedStringArray = String(Game.arg("roles", "bandit,bandit,thief,soldier,bandit,invader")).split(",")
	for i in n:
		var e: Fighter
		if Game.arg("ai", "1") == "1":
			e = EnemyFighter.new()
		else:
			e = Fighter.new()
		e.role = roles[i % roles.size()]
		e.look_seed = 100 + i * 17
		e.team = 1
		e.can_surrender = true
		e.name = "Enemy%d" % i
		var ang := (float(i) - (n - 1) * 0.5) * 0.5
		e.position = Vector3(sin(ang) * 6.0, 0.05, -cos(ang) * 6.0 - 1.0)
		add_child(e)
		e.face_instant((player.global_position - e.global_position).normalized())
		var et := SwordTrail.new()
		et.fighter = e
		add_child(et)
		enemies.append(e)
		if e is EnemyFighter:
			(e as EnemyFighter).foe = player
	_out = String(Game.arg("out", ""))
	if Game.arg("autoparry") != null:
		Events.attack_started.connect(_bot_parry)
	_parse(String(Game.arg("auto", "")))
	if Game.arg("hud_debug") != null:
		Events.combat_hit.connect(func(a: Node, v: Node, info: Dictionary) -> void: _log.append("%.2f hit %s->%s %s dmg %.0f" % [_t, a.name, v.name, info.get("move", ""), info.get("dmg", 0.0)]))
		Events.combat_blocked.connect(func(a: Node, v: Node, info: Dictionary) -> void: _log.append("%.2f %s %s->%s" % [_t, info.get("kind", ""), a.name, v.name]))
		Events.combat_parried.connect(func(a: Node, v: Node, _i: Dictionary) -> void: _log.append("%.2f parry %s by %s" % [_t, a.name, v.name]))

func _bot_parry(att: Node, mn: String) -> void:
	## Test helper: the player bot presses block so the parry window covers the strike.
	if att == player or player.bot.is_empty():
		return
	var mv := Moves.get_move(mn)
	var hit: Array = mv.get("hit", [0.3, 0.4])
	var lead := float(Game.arg("parry_lead", "0.08"))
	await get_tree().create_timer(maxf(float(hit[0]) / (att as Fighter).attack_speed - lead, 0.0)).timeout
	player.bot["block"] = true
	await get_tree().create_timer(0.35).timeout
	player.bot["block"] = false
	if Game.arg("riposte") != null:
		(player.bot["press"] as Array).append("attack_light")

func _build_ground() -> void:
	var body := StaticBody3D.new()
	body.collision_layer = 1
	add_child(body)
	var gm := ClayMesh.new()
	gm.rounded_box(Vector3(0, -0.25, 0), Vector3(90, 0.5, 90), 0.1, Color(0.8, 0.68, 0.53), 1)
	# a few obstacles: pillars, steps, a ramp and a wall to test camera collision
	var rng := RandomNumberGenerator.new()
	rng.seed = 4
	var boxes := [[Vector3(7, 0.9, -4), Vector3(1.2, 1.8, 1.2)], [Vector3(-8, 0.9, -9), Vector3(1.2, 1.8, 1.2)], [Vector3(0, 1.5, 12), Vector3(12, 3.0, 0.8)],
		[Vector3(-10, 0.2, 5), Vector3(3, 0.4, 3)], [Vector3(-10, 0.4, 7.2), Vector3(3, 0.8, 1.4)], [Vector3(-10, 0.6, 8.6), Vector3(3, 1.2, 1.4)]]
	for b in boxes:
		var c: Vector3 = b[0]
		var s: Vector3 = b[1]
		gm.rounded_box(c, s, 0.08, Color(0.86, 0.74, 0.6).darkened(rng.randf() * 0.15), 1)
		var cs := CollisionShape3D.new()
		var sh := BoxShape3D.new()
		sh.size = s
		cs.shape = sh
		cs.position = c
		body.add_child(cs)
	var gcs := CollisionShape3D.new()
	var gs := BoxShape3D.new()
	gs.size = Vector3(90, 0.5, 90)
	gcs.shape = gs
	gcs.position = Vector3(0, -0.25, 0)
	body.add_child(gcs)
	var mi := MeshInstance3D.new()
	mi.mesh = Assets.clay_mesh_to_mesh(gm)
	add_child(mi)

func _parse(s: String) -> void:
	if s == "":
		return
	for part in s.split(";"):
		var tc := part.split(":", true, 1)
		if tc.size() < 2:
			continue
		var kv := tc[1].split("=", true, 1)
		_cmds.append([float(tc[0]), kv[0], kv[1] if kv.size() > 1 else ""])
	_cmds.sort_custom(func(a: Array, b: Array) -> bool: return a[0] < b[0])
	player.bot = {"move": Vector2.ZERO, "press": []}

func _physics_process(dt: float) -> void:
	_t += dt
	while not _cmds.is_empty() and _cmds[0][0] <= _t:
		var c: Array = _cmds.pop_front()
		_exec(c[1], c[2])
	if not _frames.is_empty():
		var f: Array = _frames
		if _t >= float(f[3]):
			_shot("%s_%02d" % [f[0], f[4]])
			f[4] = int(f[4]) + 1
			f[3] = float(f[3]) + float(f[2])
			f[1] = int(f[1]) - 1
			if int(f[1]) <= 0:
				_frames = []

func _exec(cmd: String, arg: String) -> void:
	match cmd:
		"move":
			var p := arg.split(",")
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
			var p := arg.split(",")
			player.global_position = Vector3(float(p[0]), 0.05, float(p[1]))
		"face":
			var p := arg.split(",")
			player.face_instant(Vector3(float(p[0]), 0, float(p[1])).normalized())
		"shot":
			_shot(arg)
		"frames":
			var p := arg.split(",")
			_frames = [p[0], int(p[1]), float(p[2]), _t, 0]
		"log":
			_dump_state(arg)
		"quit":
			for l in _log:
				print("[log] ", l)
			get_tree().quit()

func _dump_state(tag: String) -> void:
	var s := "[state %s t=%.2f] player %s hp %.0f st %.0f po %.0f pos %s" % [tag, _t, Fighter.S.keys()[player.state], player.hp, player.stamina, player.posture, player.global_position]
	for e in enemies:
		s += " | %s %s hp %.0f st %.0f po %.0f d %.2f" % [e.name, Fighter.S.keys()[e.state], e.hp, e.stamina, e.posture, e.global_position.distance_to(player.global_position)]
		if e is EnemyFighter:
			var ef := e as EnemyFighter
			s += " brain %s plan %s tok %s" % [ef.brain, ef._plan, CombatDirector.has_token(ef, player)]
	print(s)

func _shot(shot_name: String) -> void:
	if _out == "":
		return
	await RenderingServer.frame_post_draw
	var img := get_viewport().get_texture().get_image()
	img.save_png(_out.path_join(shot_name + ".png"))
	print("[shot] ", shot_name)
