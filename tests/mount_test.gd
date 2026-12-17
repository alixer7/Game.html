extends Node3D
## Horses & camels bench.
##  Gaits (side camera, frame bursts per gait):
##    GODOT_ARGS="--fixed-fps 60" tools/shot.sh res://tests/mount_test.tscn --mode=gaits --kind=horse --out=DIR
##  Riding (player mounts, rides, slashes at a dummy, dismounts) through the TestDriver:
##    GODOT_ARGS="--fixed-fps 60" tools/shot.sh res://tests/mount_test.tscn --mode=ride --kind=horse --out=DIR --auto="..."

var mode := "gaits"
var kind := "horse"
var m: Mount
var cam3: Camera3D
var t := 0.0
var out := ""
var player: Player
var rig: CameraRig
var driver: TestDriver
var _segments: Array = []
var _bursts: Array = []       # [t0, name, count, interval]
var _burst: Array = []
var _view := "side"
var _hits := 0

func _ready() -> void:
	mode = String(Game.arg("mode", "gaits"))
	kind = String(Game.arg("kind", "horse"))
	out = String(Game.arg("out", ""))
	if out != "":
		DirAccess.make_dir_recursive_absolute(out)
	var sky := SkyRig.new()
	add_child(sky)
	sky.override_hour = float(Game.arg("hour", "16.0"))
	_build_ground()
	m = Mount.new()
	m.setup(kind, int(Game.arg("variant", "1")), "Barq")
	add_child(m)
	m.place(Vector3(0, 0.02, 0), 0.0)
	Events.combat_hit.connect(func(a: Node, v: Node, i: Dictionary) -> void:
		_hits += 1
		print("[hit] %s -> %s dmg %.1f move %s" % [a.name, v.name, float(i.get("dmg", 0.0)), i.get("move", "")]))
	Events.combat_blocked.connect(func(a: Node, v: Node, i: Dictionary) -> void:
		print("[block] %s -> %s %s" % [a.name, v.name, i.get("kind", "")]))
	if mode == "gaits":
		_setup_gaits()
	else:
		_setup_ride()

func _build_ground() -> void:
	var body := StaticBody3D.new()
	var cs := CollisionShape3D.new()
	var sh := BoxShape3D.new()
	sh.size = Vector3(600, 1.0, 600)
	cs.shape = sh
	cs.position.y = -0.5
	body.add_child(cs)
	var mi := MeshInstance3D.new()
	var pm := PlaneMesh.new()
	pm.size = Vector2(600, 600)
	pm.subdivide_width = 60
	pm.subdivide_depth = 60
	mi.mesh = pm
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(0.82, 0.7, 0.52)
	mat.roughness = 1.0
	mi.material_override = mat
	body.add_child(mi)
	add_child(body)
	# chequer marks so motion and foot planting are readable
	var mm := MultiMeshInstance3D.new()
	var mmesh := MultiMesh.new()
	mmesh.transform_format = MultiMesh.TRANSFORM_3D
	var bm := BoxMesh.new()
	bm.size = Vector3(0.5, 0.02, 0.5)
	mmesh.mesh = bm
	mmesh.instance_count = 41 * 41
	var k := 0
	for i in 41:
		for j in 41:
			mmesh.set_instance_transform(k, Transform3D(Basis.IDENTITY, Vector3((i - 20) * 4.0, 0.0, (j - 20) * 4.0 - 60.0)))
			k += 1
	mm.multimesh = mmesh
	var mat2 := StandardMaterial3D.new()
	mat2.albedo_color = Color(0.55, 0.42, 0.3)
	mm.material_override = mat2
	add_child(mm)
	# a ramp to check slopes
	var ramp := StaticBody3D.new()
	var rcs := CollisionShape3D.new()
	var rsh := BoxShape3D.new()
	rsh.size = Vector3(10, 1.0, 24)
	rcs.shape = rsh
	ramp.add_child(rcs)
	var rmi := MeshInstance3D.new()
	var rbm := BoxMesh.new()
	rbm.size = rsh.size
	rmi.mesh = rbm
	rmi.material_override = mat2
	ramp.add_child(rmi)
	ramp.transform = Transform3D(Basis(Vector3.RIGHT, deg_to_rad(10.0)), Vector3(-30, 1.3, -20))
	add_child(ramp)

# -----------------------------------------------------------------------------
func _setup_gaits() -> void:
	m.external = true
	cam3 = Camera3D.new()
	cam3.fov = 50.0
	add_child(cam3)
	cam3.current = true
	var sp: Dictionary = m.P.speed
	# [start time, speed, yaw rate]
	_segments = [[0.0, 0.0, 0.0], [2.5, sp.walk, 0.0], [7.0, sp.trot, 0.0], [11.0, sp.canter, 0.0], [15.0, sp.gallop, 0.0],
		[20.0, sp.trot, 0.35], [23.0, 0.0, 0.0], [25.0, 0.0, 0.9], [27.5, 0.0, 0.0]]
	var cyc := func(v: float, c: float) -> float: return c / v / 8.0
	var g: Array = Mount.GAITS[kind]
	_bursts = [[1.5, "stand", 1, 0.1],
		[5.0, "walk", 8, cyc.call(float(sp.walk), float(g[1].cyc))],
		[9.5, "trot", 8, cyc.call(float(sp.trot), float(g[2].cyc))],
		[13.5, "canter", 8, cyc.call(float(sp.canter), float(g[3].cyc))],
		[18.5, "gallop", 8, cyc.call(float(sp.gallop), float(g[4].cyc))],
		[22.0, "turn", 2, 0.5], [26.0, "spin", 3, 0.4]]
	if kind == "camel":
		_bursts.append([29.0, "kneel_a", 1, 0.1])
		_bursts.append([30.6, "kneel_b", 1, 0.1])
		_bursts.append([33.0, "couched", 1, 0.1])

func _setup_ride() -> void:
	player = Player.new()
	player.name = "Player"
	player.position = Vector3(-1.5, 0.05, 0.4)
	add_child(player)
	player.face_instant(Vector3(1, 0, 0))
	var tr := SwordTrail.new()
	tr.fighter = player
	add_child(tr)
	add_child(CombatFX.new())
	rig = CameraRig.new()
	add_child(rig)
	rig.set_follow(player)
	player.cam = rig
	var hud := Hud.new()
	hud.name = "Hud"
	add_child(hud)
	# dummies along the ride
	var n := int(Game.arg("dummies", "2"))
	for i in n:
		var e: Fighter = EnemyFighter.new() if Game.arg("ai", "0") == "1" else Fighter.new()
		e.role = "bandit"
		e.look_seed = 300 + i * 7
		e.team = 1
		e.name = "Dummy%d" % i
		e.position = Vector3(1.4 if i % 2 == 0 else -1.3, 0.05, [-6.0, -40.0, -60.0][i % 3])
		add_child(e)
		e.face_instant(Vector3(-signf(e.global_position.x), 0, 0))
	driver = TestDriver.new()
	add_child(driver)
	driver.setup(player, rig, String(Game.arg("auto", "")), out)
	driver.extra_log = func() -> String:
		return "mount %s gait %s speed %.1f stamina %.0f rider %s hits %d" % [m.global_position, Mount.G.keys()[m.gait], m.speed, m.stamina,
			Fighter.S.keys()[player.state] + (" riding" if player.mount else ""), _hits]
	driver.command.connect(func(c: String, a: String) -> void:
		if c == "mounted_view":
			rig.yaw = deg_to_rad(float(a)))

# -----------------------------------------------------------------------------
func _physics_process(dt: float) -> void:
	t += dt
	if mode != "gaits":
		if Game.arg("dbgpos") != null and t < 0.7 and int(t * 60.0) % 4 == 0:
			print("[dbg t=%.2f] mount %s player %s" % [t, m.global_position, player.global_position])
		return
	# speed schedule
	var seg: Array = _segments[0]
	for s: Array in _segments:
		if t >= float(s[0]):
			seg = s
	m.want_speed = float(seg[1])
	if float(seg[2]) != 0.0:
		m.want_yaw = m.rotation.y + float(seg[2])
	else:
		m.want_yaw = m.rotation.y
	if kind == "camel" and t > 28.0:
		m.kneel_target = 1.0
	# camera from the side
	var right := m.global_basis.x
	var c := m.global_position + right * 6.2 + Vector3(0, 1.25, 0) - m.global_basis.z * 0.3
	cam3.global_position = c
	cam3.look_at(m.global_position + Vector3(0, 1.05, 0), Vector3.UP)
	# bursts
	if _burst.is_empty() and not _bursts.is_empty() and t >= float(_bursts[0][0]):
		var b: Array = _bursts.pop_front()
		_burst = [b[1], int(b[2]), float(b[3]), t, 0]
	if not _burst.is_empty() and t >= float(_burst[3]):
		_shot("%s_%s_%02d" % [kind, _burst[0], _burst[4]])
		_burst[4] = int(_burst[4]) + 1
		_burst[3] = float(_burst[3]) + float(_burst[2])
		_burst[1] = int(_burst[1]) - 1
		if int(_burst[1]) <= 0:
			_burst = []
	if int(t * 60.0) % 60 == 0:
		print("[gait t=%.1f] gait %s speed %.2f freq %.2f pos %s feet %s" % [t, Mount.G.keys()[m.gait], m.speed, m.freq, m.global_position, m.foot_mode])
	if t > (35.0 if kind == "camel" else 29.0):
		get_tree().quit()

func _shot(nm: String) -> void:
	if out == "":
		return
	await RenderingServer.frame_post_draw
	get_viewport().get_texture().get_image().save_png(out.path_join(nm + ".png"))
