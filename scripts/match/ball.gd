class_name Ball
extends Node3D
## Football physics: gravity, aerodynamic drag (with drag crisis), Magnus force from
## spin, bounce with tangential friction (spin <-> velocity coupling), rolling
## resistance on grass, goal frame (posts / crossbar) and net collisions, boards.

signal kicked(player, velocity: Vector3)
signal hit_woodwork(point: Vector3, strength: float)
signal hit_net(strength: float)
signal bounced(strength: float)

const RADIUS := Pitch.BALL_RADIUS
const MASS := 0.43
const GRAVITY := 9.81
const AIR_DENSITY := 1.2
const AREA := PI * RADIUS * RADIUS
# hollow sphere: I = 2/3 m r^2
const INERTIA_FACTOR := 2.0 / 3.0
const MAGNUS_K := 0.5 * AIR_DENSITY * AREA * RADIUS / MASS
const ROLL_RESIST := 0.55          # m/s^2 constant part on grass
const ROLL_RESIST_V := 0.075       # per (m/s)
const BOUNCE_E := 0.64
const BOUNCE_MU := 0.42
const SLIDE_MU := 0.32
const POST_E := 0.72
const SUBSTEPS := 4

var vel := Vector3.ZERO
var spin := Vector3.ZERO
var owner_player = null           # player keeping the ball under close control
var last_touch = null              # last player to touch the ball
var last_touch_team := -1
var last_kick_time := -100.0
var held := false                  # held in a goalkeeper's hands / placed for a set piece
var in_net := false
var sim_time := 0.0

var _visual: Node3D
var _shadow: MeshInstance3D
var _orient := Basis.IDENTITY


static func make() -> Ball:
	var b := Ball.new()
	b.name = "Ball"
	var vis := MeshInstance3D.new()
	vis.name = "Visual"
	var sm := SphereMesh.new()
	sm.radius = RADIUS
	sm.height = RADIUS * 2.0
	sm.radial_segments = 48
	sm.rings = 24
	vis.mesh = sm
	var mat := ShaderMaterial.new()
	mat.shader = load("res://assets/shaders/ball.gdshader")
	vis.material_override = mat
	b.add_child(vis)
	var sh := MeshInstance3D.new()
	sh.name = "Shadow"
	var qm := PlaneMesh.new()
	qm.size = Vector2(0.46, 0.46)
	sh.mesh = qm
	var smat := ShaderMaterial.new()
	smat.shader = load("res://assets/shaders/blob_shadow.gdshader")
	sh.material_override = smat
	sh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	b.add_child(sh)
	b.position = Vector3(0.0, RADIUS, 0.0)
	return b


func _ready() -> void:
	_visual = get_node_or_null("Visual")
	_shadow = get_node_or_null("Shadow")
	if _shadow:
		_shadow.top_level = true


func is_airborne() -> bool:
	return position.y > RADIUS + 0.03 or vel.y > 0.3


func ground_speed() -> float:
	return Vector2(vel.x, vel.z).length()


func place(p: Vector3) -> void:
	position = Vector3(p.x, maxf(p.y, RADIUS), p.z)
	vel = Vector3.ZERO
	spin = Vector3.ZERO
	in_net = false
	reset_physics_interpolation()


func kick(v: Vector3, s: Vector3, by = null) -> void:
	held = false
	vel = v
	spin = s
	if position.y < RADIUS:
		position.y = RADIUS
	if by != null:
		last_touch = by
		last_touch_team = by.team
	last_kick_time = sim_time
	owner_player = null
	kicked.emit(by, v)


func touch(by) -> void:
	last_touch = by
	last_touch_team = by.team


func step(dt: float) -> void:
	sim_time += dt
	if held:
		return
	var h := dt / SUBSTEPS
	for i in SUBSTEPS:
		_substep(h)
	# visual rotation from the angular velocity
	var w := spin.length()
	if w > 0.001:
		_orient = Basis(spin / w, w * dt) * _orient
		_orient = _orient.orthonormalized()


func _process(_delta: float) -> void:
	if _visual:
		_visual.basis = _orient
	if _shadow:
		var gp := global_position
		_shadow.global_position = Vector3(gp.x, 0.015, gp.z)
		var hgt := maxf(0.0, gp.y - RADIUS)
		var s := 1.0 + hgt * 0.35
		_shadow.scale = Vector3(s, 1.0, s)
		var mat := _shadow.material_override as ShaderMaterial
		if mat:
			mat.set_shader_parameter("opacity", clampf(0.55 - hgt * 0.06, 0.12, 0.55))


func _substep(h: float) -> void:
	var p := position
	var v := vel
	var speed := v.length()
	var contact := p.y <= RADIUS + 0.002 and v.y <= 0.05
	var acc := Vector3(0.0, -GRAVITY, 0.0)
	if speed > 0.05:
		# drag crisis: Cd falls from ~0.45 to ~0.2 between 9 and 16 m/s
		var cd := lerpf(0.45, 0.2, smoothstep(9.0, 16.0, speed))
		var k := 0.5 * AIR_DENSITY * cd * AREA / MASS
		acc -= v * speed * k
		if not contact:
			acc += MAGNUS_K * spin.cross(v) * 0.9
	if contact:
		acc.y = 0.0
	v += acc * h
	p += v * h
	# spin decay in the air
	spin *= exp(-0.35 * h)

	if p.y <= RADIUS:
		p.y = RADIUS
		var vn := -v.y
		var vt := Vector3(v.x, 0.0, v.z)
		var r := Vector3(0.0, -RADIUS, 0.0)
		var slip := vt + spin.cross(r)
		var slip_len := slip.length()
		var k_rot := 1.0 + 1.0 / INERTIA_FACTOR  # contact point response factor (2.5)
		if vn > 0.45:
			var e := BOUNCE_E * lerpf(1.0, 0.85, clampf(vn / 12.0, 0.0, 1.0))
			v.y = vn * e
			if slip_len > 1e-4:
				var j := minf(BOUNCE_MU * (1.0 + e) * vn, slip_len / k_rot)
				var dir := slip / slip_len
				v -= dir * j
				spin += r.cross(-dir * j) / (INERTIA_FACTOR * RADIUS * RADIUS)
			if vn > 1.5:
				bounced.emit(vn)
		else:
			v.y = 0.0
			# sliding friction drives the ball towards pure rolling
			if slip_len > 1e-4:
				var j2 := minf(SLIDE_MU * GRAVITY * h, slip_len / k_rot)
				var dir2 := slip / slip_len
				v -= dir2 * j2
				spin += r.cross(-dir2 * j2) / (INERTIA_FACTOR * RADIUS * RADIUS)
			# rolling resistance (grass)
			var gs := Vector2(v.x, v.z).length()
			if gs > 1e-4:
				var dec := (ROLL_RESIST + ROLL_RESIST_V * gs) * h
				var f := maxf(0.0, gs - dec) / gs
				v.x *= f
				v.z *= f
				# keep the spin consistent with rolling
				var roll := Vector3(v.z, 0.0, -v.x) / RADIUS
				spin.x = lerpf(spin.x, roll.x, 0.25)
				spin.z = lerpf(spin.z, roll.z, 0.25)
			else:
				v.x = 0.0
				v.z = 0.0
			spin.y *= exp(-3.0 * h)
	position = p
	vel = v
	_collide_goals()
	_collide_boards()


func _collide_goals() -> void:
	for side in [-1, 1]:
		var p := position
		var v := vel
		var gx: float = Pitch.HALF_LENGTH * side
		if absf(p.x - gx) > 3.0 or absf(p.z) > Pitch.GOAL_HALF_WIDTH + 1.0:
			continue
		# posts and crossbar (front frame)
		var hit := false
		for pz in [-Pitch.GOAL_HALF_WIDTH, Pitch.GOAL_HALF_WIDTH]:
			hit = _collide_segment(Vector3(gx, 0.0, pz), Vector3(gx, Pitch.GOAL_HEIGHT, pz), Pitch.POST_RADIUS, POST_E) or hit
		hit = _collide_segment(Vector3(gx, Pitch.GOAL_HEIGHT, -Pitch.GOAL_HALF_WIDTH), Vector3(gx, Pitch.GOAL_HEIGHT, Pitch.GOAL_HALF_WIDTH), Pitch.POST_RADIUS, POST_E) or hit
		p = position
		v = vel
		# net: an absorbing box behind the line
		var back: float = gx + Pitch.GOAL_DEPTH * side
		var inside_x: bool = (p.x - gx) * side > 0.0 and (p.x - back) * side < 0.0
		var depth_in: float = (p.x - gx) * side
		if inside_x and absf(p.z) < Pitch.GOAL_HALF_WIDTH + 0.05 and p.y < Pitch.GOAL_HEIGHT + 0.05:
			in_net = true
		# back net (slanted: top bar is 1 m behind the line, bottom at full depth)
		var top_depth := 1.0
		var y_frac := clampf(p.y / Pitch.GOAL_HEIGHT, 0.0, 1.0)
		var back_at_y: float = lerpf(Pitch.GOAL_DEPTH, top_depth, y_frac)
		if absf(p.z) < Pitch.GOAL_HALF_WIDTH and p.y < Pitch.GOAL_HEIGHT and depth_in > 0.0:
			if depth_in > back_at_y - RADIUS and v.x * side > 0.0:
				var s := absf(v.x)
				p.x = gx + (back_at_y - RADIUS) * side
				v.x = -v.x * 0.12
				v.y *= 0.5
				v.z *= 0.5
				spin *= 0.3
				if s > 2.0:
					hit_net.emit(s)
			# side nets
			if absf(p.z) > Pitch.GOAL_HALF_WIDTH - RADIUS and v.z * signf(p.z) > 0.0:
				var s2 := absf(v.z)
				p.z = (Pitch.GOAL_HALF_WIDTH - RADIUS) * signf(p.z)
				v.z = -v.z * 0.12
				v.x *= 0.6
				if s2 > 2.0:
					hit_net.emit(s2)
			# roof net
			if p.y > Pitch.GOAL_HEIGHT - RADIUS and v.y > 0.0:
				p.y = Pitch.GOAL_HEIGHT - RADIUS
				v.y = -v.y * 0.1
				v.x *= 0.6
				v.z *= 0.6
		elif depth_in > 0.0 and depth_in < Pitch.GOAL_DEPTH + RADIUS:
			# hitting the netting from outside (side netting / roof)
			if absf(p.z) < Pitch.GOAL_HALF_WIDTH + RADIUS and absf(p.z) > Pitch.GOAL_HALF_WIDTH - 0.01 and p.y < Pitch.GOAL_HEIGHT:
				if v.z * signf(p.z) < 0.0:
					p.z = (Pitch.GOAL_HALF_WIDTH + RADIUS) * signf(p.z)
					v.z = -v.z * 0.15
					v.x *= 0.6
					hit_net.emit(absf(v.z))
			elif absf(p.z) < Pitch.GOAL_HALF_WIDTH and p.y < Pitch.GOAL_HEIGHT + RADIUS and p.y > Pitch.GOAL_HEIGHT and v.y < 0.0:
				p.y = Pitch.GOAL_HEIGHT + RADIUS
				v.y = -v.y * 0.15
				v.x *= 0.7
				v.z *= 0.7
		position = p
		vel = v
		if hit:
			hit_woodwork.emit(p, v.length())


func _collide_segment(a: Vector3, b: Vector3, r: float, e: float) -> bool:
	var p := position
	var v := vel
	var ab := b - a
	var t := clampf((p - a).dot(ab) / ab.length_squared(), 0.0, 1.0)
	var c := a + ab * t
	var d := p - c
	var dist := d.length()
	var min_d := r + RADIUS
	if dist >= min_d or dist < 1e-5:
		return false
	var n := d / dist
	var vn := v.dot(n)
	position = p + n * (min_d - dist)
	if vn < 0.0:
		var vt := v - n * vn
		vel = vt * 0.85 - n * vn * e
		spin *= 0.6
		return true
	return false


func _collide_boards() -> void:
	var p := position
	var v := vel
	var bx := Pitch.HALF_LENGTH + Pitch.RUNOFF_END - 0.3
	var bz := Pitch.HALF_WIDTH + Pitch.RUNOFF_SIDE - 0.3
	if p.y < 1.0:
		if absf(p.x) > bx and v.x * signf(p.x) > 0.0:
			p.x = bx * signf(p.x)
			v.x = -v.x * 0.35
			v.z *= 0.7
		if absf(p.z) > bz and v.z * signf(p.z) > 0.0:
			p.z = bz * signf(p.z)
			v.z = -v.z * 0.35
			v.x *= 0.7
	position = p
	vel = v


# ---------------------------------------------------------------------------
# Prediction helpers (used by players / AI / pass solver)
# ---------------------------------------------------------------------------

## Simulates the ball forward without touching the real state. Returns an array of
## positions sampled every `dt` seconds for `duration` seconds.
func predict(duration: float, dt := 0.05) -> PackedVector3Array:
	return Ball.simulate(position, vel, spin, duration, dt)


static func simulate(p0: Vector3, v0: Vector3, s0: Vector3, duration: float, dt := 0.05) -> PackedVector3Array:
	var sim := _SimBall.new()
	sim.p = p0
	sim.v = v0
	sim.s = s0
	var out := PackedVector3Array()
	var n := int(ceil(duration / dt))
	out.append(p0)
	for i in n:
		sim.advance(dt)
		out.append(sim.p)
	return out


class _SimBall:
	var p: Vector3
	var v: Vector3
	var s: Vector3

	func advance(dt: float) -> void:
		var steps := 2
		var h := dt / steps
		for i in steps:
			var speed := v.length()
			var contact := p.y <= RADIUS + 0.002 and v.y <= 0.05
			var acc := Vector3(0.0, -GRAVITY, 0.0)
			if speed > 0.05:
				var cd := lerpf(0.45, 0.2, smoothstep(9.0, 16.0, speed))
				var k := 0.5 * AIR_DENSITY * cd * AREA / MASS
				acc -= v * speed * k
				if not contact:
					acc += MAGNUS_K * s.cross(v) * 0.9
			v += acc * h
			p += v * h
			s *= exp(-0.35 * h)
			if p.y <= RADIUS:
				p.y = RADIUS
				var vn := -v.y
				if vn > 0.45:
					var e := BOUNCE_E * lerpf(1.0, 0.85, clampf(vn / 12.0, 0.0, 1.0))
					v.y = vn * e
					var vt := Vector3(v.x, 0.0, v.z)
					var slip := vt + s.cross(Vector3(0.0, -RADIUS, 0.0))
					var sl := slip.length()
					if sl > 1e-4:
						var j := minf(BOUNCE_MU * (1.0 + e) * vn, sl / 2.5)
						v -= slip / sl * j
					s *= 0.5
				else:
					v.y = 0.0
					var gs := Vector2(v.x, v.z).length()
					if gs > 1e-4:
						var dec := (ROLL_RESIST + ROLL_RESIST_V * gs) * h
						var f := maxf(0.0, gs - dec) / gs
						v.x *= f
						v.z *= f
					s *= exp(-4.0 * h)
