class_name CombatFX
extends Node3D
## Contact effects for combat: metal sparks (block / parry), clay-dust puffs and
## cloth flecks (clean hits), shockwave ring (parry / guard break), camera shake,
## hitstop requests, haptics and sounds. Pooled one-shot CPU particles.

var _sparks: Array[CPUParticles3D] = []
var _dust: Array[CPUParticles3D] = []
var _rings: Array[MeshInstance3D] = []
var _i_s := 0
var _i_d := 0
var _i_r := 0
var _ring_t: Array[float] = []

func _ready() -> void:
	for i in 8:
		_sparks.append(_make_sparks())
		_dust.append(_make_dust())
	for i in 4:
		var r := MeshInstance3D.new()
		var tm := TorusMesh.new()
		tm.inner_radius = 0.92
		tm.outer_radius = 1.0
		tm.rings = 24
		tm.ring_segments = 6
		r.mesh = tm
		var m := StandardMaterial3D.new()
		m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		m.albedo_color = Color(1, 0.9, 0.6, 0.0)
		m.cull_mode = BaseMaterial3D.CULL_DISABLED
		r.material_override = m
		r.visible = false
		r.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(r)
		_rings.append(r)
		_ring_t.append(0.0)
	Events.combat_hit.connect(_on_hit)
	Events.combat_blocked.connect(_on_block)
	Events.combat_parried.connect(_on_parry)

func _make_sparks() -> CPUParticles3D:
	var p := CPUParticles3D.new()
	p.emitting = false
	p.one_shot = true
	p.amount = 26
	p.lifetime = 0.42
	p.explosiveness = 0.95
	p.direction = Vector3(0, 1, 0)
	p.spread = 180.0
	p.initial_velocity_min = 2.5
	p.initial_velocity_max = 7.0
	p.gravity = Vector3(0, -9.0, 0)
	p.scale_amount_min = 0.5
	p.scale_amount_max = 1.0
	p.local_coords = false
	# velocity-aligned streaks: a thin box stretched along Y reads as a spark from any angle
	p.particle_flag_align_y = true
	var q := BoxMesh.new()
	q.size = Vector3(0.012, 0.09, 0.012)
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.vertex_color_use_as_albedo = true
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	q.material = m
	p.mesh = q
	var g := Gradient.new()
	g.set_color(0, Color(2.4, 1.9, 0.9, 1))
	g.set_color(1, Color(1.6, 0.5, 0.1, 0))
	p.color_ramp = g
	add_child(p)
	return p

func _make_dust() -> CPUParticles3D:
	var p := CPUParticles3D.new()
	p.emitting = false
	p.one_shot = true
	p.amount = 14
	p.lifetime = 0.55
	p.explosiveness = 0.9
	p.direction = Vector3(0, 1, 0)
	p.spread = 70.0
	p.initial_velocity_min = 0.8
	p.initial_velocity_max = 2.6
	p.gravity = Vector3(0, -2.5, 0)
	p.damping_min = 2.0
	p.damping_max = 4.0
	p.scale_amount_min = 0.6
	p.scale_amount_max = 1.4
	p.local_coords = false
	var s := SphereMesh.new()
	s.radius = 0.035
	s.height = 0.07
	s.radial_segments = 6
	s.rings = 3
	var m := StandardMaterial3D.new()
	m.vertex_color_use_as_albedo = true
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.roughness = 1.0
	s.material = m
	p.mesh = s
	var g := Gradient.new()
	g.set_color(0, Color(0.9, 0.82, 0.7, 1))
	g.set_color(1, Color(0.85, 0.75, 0.62, 0))
	p.color_ramp = g
	var c := Curve.new()
	c.add_point(Vector2(0, 0.6))
	c.add_point(Vector2(0.3, 1.0))
	c.add_point(Vector2(1, 0.2))
	p.scale_amount_curve = c
	add_child(p)
	return p

func sparks(at: Vector3, strength := 1.0) -> void:
	var p := _sparks[_i_s]
	_i_s = (_i_s + 1) % _sparks.size()
	p.global_position = at
	p.amount = int(14 + 22 * strength)
	p.initial_velocity_max = 4.0 + 4.0 * strength
	p.restart()
	p.emitting = true

func dust(at: Vector3, col := Color(0.9, 0.82, 0.7)) -> void:
	var p := _dust[_i_d]
	_i_d = (_i_d + 1) % _dust.size()
	p.global_position = at
	var g := p.color_ramp
	g.set_color(0, col)
	g.set_color(1, Color(col, 0.0))
	p.restart()
	p.emitting = true

func ring(at: Vector3, normal: Vector3, col := Color(1, 0.9, 0.6)) -> void:
	var r := _rings[_i_r]
	_ring_t[_i_r] = 0.0
	_i_r = (_i_r + 1) % _rings.size()
	r.global_position = at
	var n := normal.normalized() if normal.length() > 0.01 else Vector3.UP
	r.global_basis = ClayMesh.basis_y_to(n)
	(r.material_override as StandardMaterial3D).albedo_color = col
	r.visible = true

func _process(dt: float) -> void:
	for i in _rings.size():
		var r := _rings[i]
		if not r.visible:
			continue
		_ring_t[i] += dt
		var t := _ring_t[i] / 0.28
		if t >= 1.0:
			r.visible = false
			continue
		var s := 0.15 + t * 0.9
		r.scale = Vector3(s, s * 0.3, s)
		var m := r.material_override as StandardMaterial3D
		m.albedo_color.a = (1.0 - t) * 0.8

func _involves_player(a: Node, b: Node) -> bool:
	return a == Game.player or b == Game.player

func _on_hit(att: Node, victim: Node, info: Dictionary) -> void:
	var p: Vector3 = info.get("point", Vector3.ZERO)
	var v := victim as Fighter
	var col := Color(0.9, 0.82, 0.7)
	if v and v.look.has("top_col"):
		col = (v.look.top_col as Color).lerp(Color(0.9, 0.82, 0.7), 0.4)
	dust(p, col)
	if info.get("heavy", false) or info.get("critical", false):
		dust(p + Vector3(0, 0.1, 0), col.lightened(0.2))
	if _involves_player(att, victim):
		var s := 0.32 if info.get("heavy", false) else 0.2
		if info.get("critical", false):
			s = 0.5
		if victim == Game.player:
			s += 0.15
		Events.request_screen_shake.emit(s, 0.25)
		if Settings.get_value("vibration", true):
			Input.vibrate_handheld(35 if victim == Game.player else 20)
	Audio.play_3d("hit_flesh", p, 0.0, 0.12)

func _on_block(att: Node, defender: Node, info: Dictionary) -> void:
	var p: Vector3 = info.get("point", Vector3.ZERO)
	var gb: bool = info.get("kind", "") == "guard_break"
	sparks(p, 1.0 if gb or info.get("heavy", false) else 0.6)
	if gb:
		ring(p, (defender as Node3D).global_position - (att as Node3D).global_position, Color(1, 0.5, 0.25))
	if _involves_player(att, defender):
		Events.request_screen_shake.emit(0.28 if gb else 0.14, 0.2)
	Audio.play_3d("sword_clash", p, 0.0, 0.1)

func _on_parry(att: Node, defender: Node, info: Dictionary) -> void:
	var p: Vector3 = info.get("point", Vector3.ZERO)
	sparks(p, 1.6)
	ring(p, (defender as Node3D).global_position - (att as Node3D).global_position, Color(1, 0.92, 0.6))
	if _involves_player(att, defender):
		Events.request_screen_shake.emit(0.3, 0.2)
		if Settings.get_value("vibration", true):
			Input.vibrate_handheld(40)
	Audio.play_3d("sword_parry", p, 2.0, 0.06)
