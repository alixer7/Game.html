class_name Ball
extends Node3D
## Football physics for a FIFA size-5 ball (r = 0.11 m, m = 0.43 kg).
##
##  Air:   gravity, aerodynamic drag with the drag crisis (Cd ~0.47 below ~9 m/s,
##         ~0.22 above ~15 m/s, a little more drag with spin), Magnus lift with a
##         saturating lift coefficient Cl(S) of the spin parameter S = r w / v
##         (curl, dip, float), slow spin decay, and the erratic "knuckle" wobble of
##         hard, almost spinless strikes.
##  Grass: impacts with a restitution that falls with impact speed, Coulomb friction
##         at the contact point (spin <-> velocity coupling: backspin checks up,
##         topspin skips on, a spinless lofted ball loses pace when it lands),
##         skidding that turns into rolling, rolling resistance, sidespin that dies.
##  Frame: swept (continuous) collisions with posts and crossbar, absorbing nets,
##         advertising boards.
##
## One integrator (Ball.Sim) drives the real ball and every prediction (AI, keeper,
## kick solver), so what the players expect is exactly what the ball does.

signal kicked(player, velocity: Vector3)
signal hit_woodwork(point: Vector3, strength: float)
signal hit_net(strength: float)
signal bounced(strength: float)

const RADIUS := Pitch.BALL_RADIUS
const MASS := 0.43
const GRAVITY := 9.81
const AIR_DENSITY := 1.2
const AREA := PI * RADIUS * RADIUS
const INERTIA_FACTOR := 2.0 / 3.0                    # thin shell: I = 2/3 m r^2
const AERO_K := 0.5 * AIR_DENSITY * AREA / MASS       # acceleration per unit (C * v^2)
# drag: subcritical / supercritical coefficients and the drag-crisis band (m/s)
const CD_SUB := 0.47
const CD_SUPER := 0.22
const CD_V0 := 9.0
const CD_V1 := 15.0
const SPIN_DRAG := 0.12                               # Cd += SPIN_DRAG * S in the air
# grass
const ROLL_RESIST := 0.5                              # m/s^2, constant part (rolling resistance)
const ROLL_RESIST_V := 0.07                           # 1/s, speed-proportional part
const SLIDE_MU := 0.38                                # skidding ball on grass
const BOUNCE_MU := 0.5                                # friction during an impact
const BOUNCE_E := 0.7                                 # restitution of a gentle bounce
const BOUNCE_E_DROP := 0.18                           # less for hard impacts
const BOUNCE_MIN := 0.35                              # m/s: below this the ball stays down
const POST_E := 0.7
const MAX_SPIN := 420.0                               # rad/s (a rolling ball at 40 m/s spins at ~360)
const SUB_DT := 1.0 / 120.0                           # integration step

var vel := Vector3.ZERO
var spin := Vector3.ZERO           # angular velocity (rad/s)
var owner_player = null            # player keeping the ball under close control
var last_touch = null              # last player to touch the ball
var last_touch_team := -1
var last_kick_time := -100.0
var held := false                  # held in a goalkeeper's hands / placed for a set piece
var in_net := false
var sim_time := 0.0

var _sim := Sim.new()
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


# =====================================================================
# aerodynamic / contact coefficients (shared by the ball, the predictions and
# the kick solver's rolling tables)
# =====================================================================

## drag coefficient at speed v (m/s) with spin parameter sp
static func drag_cd(v: float, sp := 0.0) -> float:
	var x := clampf((v - CD_V0) / (CD_V1 - CD_V0), 0.0, 1.0)
	return CD_SUB + (CD_SUPER - CD_SUB) * x * x * (3.0 - 2.0 * x) + SPIN_DRAG * minf(sp, 0.6)


## lift (Magnus) coefficient for spin parameter sp: ~1.1 S for gentle spin,
## saturating towards ~0.35 for very high spin
static func lift_cl(sp: float) -> float:
	return 1.1 * sp / (1.0 + 2.2 * sp)


## coefficient of restitution of an impact on grass at normal speed vn
static func restitution(vn: float) -> float:
	var x := clampf((vn - 1.0) / 13.0, 0.0, 1.0)
	return BOUNCE_E - BOUNCE_E_DROP * x * x * (3.0 - 2.0 * x)


## deceleration of a ball rolling on the grass at speed v (grass + air)
static func roll_decel(v: float) -> float:
	return ROLL_RESIST + ROLL_RESIST_V * v + AERO_K * drag_cd(v) * v * v


# =====================================================================
# state helpers
# =====================================================================

func is_airborne() -> bool:
	return position.y > RADIUS + 0.03 or vel.y > 0.3


func ground_speed() -> float:
	return Vector2(vel.x, vel.z).length()


func place(p: Vector3) -> void:
	position = Vector3(p.x, maxf(p.y, RADIUS), p.z)
	vel = Vector3.ZERO
	spin = Vector3.ZERO
	in_net = false
	_sim.ft = 0.0
	_sim.kn = 0.0
	reset_physics_interpolation()


func kick(v: Vector3, s: Vector3, by = null) -> void:
	held = false
	vel = v
	spin = s.limit_length(MAX_SPIN)
	if position.y < RADIUS:
		position.y = RADIUS
	# a hard, almost spinless strike wobbles in flight (seed of the wobble pattern)
	var spd := v.length()
	_sim.ft = 0.0
	_sim.kn = 0.0
	if spd > 19.0 and RADIUS * spin.length() / spd < 0.05:
		_sim.kn = randf_range(0.15, 1.0)
	if by != null:
		last_touch = by
		last_touch_team = by.team
	last_kick_time = sim_time
	owner_player = null
	kicked.emit(by, v)


func touch(by) -> void:
	last_touch = by
	last_touch_team = by.team


## sets the horizontal velocity of a ball kept on the ground at a player's
## feet (sole / inside of the foot), spinning as it rolls
func roll_with(v: Vector3) -> void:
	vel.x = v.x
	vel.z = v.z
	if position.y < RADIUS + 0.02:
		spin.x = v.z / RADIUS
		spin.z = -v.x / RADIUS


func step(dt: float) -> void:
	sim_time += dt
	if held:
		return
	var s := _sim
	s.p = position
	s.v = vel
	s.s = spin
	s.in_net = in_net
	s.ev_bounce = 0.0
	s.ev_wood = 0.0
	s.ev_net = 0.0
	s.advance(dt)
	position = s.p
	vel = s.v
	spin = s.s
	in_net = s.in_net
	if s.ev_bounce > 1.5:
		bounced.emit(s.ev_bounce)
	if s.ev_wood > 0.0:
		hit_woodwork.emit(s.ev_wood_pt, s.ev_wood)
	if s.ev_net > 2.0:
		hit_net.emit(s.ev_net)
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
		var sc := 1.0 + hgt * 0.35
		_shadow.scale = Vector3(sc, 1.0, sc)
		var mat := _shadow.material_override as ShaderMaterial
		if mat:
			mat.set_shader_parameter("opacity", clampf(0.55 - hgt * 0.06, 0.12, 0.55))


## Bounces the free ball off a player's body (a soft vertical cylinder of radius
## body_r around `center`, moving with body_vel). Returns true on impact.
func collide_body(center: Vector3, body_r: float, body_h: float, body_vel: Vector3, e := 0.32) -> bool:
	if position.y > body_h + RADIUS:
		return false
	var rel := Vector3(position.x - center.x, 0.0, position.z - center.z)
	var d := rel.length()
	var min_d := body_r + RADIUS
	if d >= min_d or d < 1e-4:
		return false
	var n := rel / d
	var vr := vel - Vector3(body_vel.x, 0.0, body_vel.z)
	var vn := vr.dot(n)
	if vn >= 0.0:
		return false
	var vt := vr - n * vn
	# limbs are not a cylinder: the rebound direction scatters a little
	var n2 := n.rotated(Vector3.UP, randf_range(-0.22, 0.22))
	var out := vt * 0.55 - n2 * (vn * e)
	vel = out + Vector3(body_vel.x, 0.0, body_vel.z) * 0.85
	spin *= 0.25
	position.x = center.x + n.x * (min_d + 0.005)
	position.z = center.z + n.z * (min_d + 0.005)
	_sim.ft = 0.0
	_sim.kn = 0.0
	return true


# =====================================================================
# predictions (players / AI / kick solver)
# =====================================================================

## Simulates the ball forward without touching the real state. Returns positions
## sampled every `dt` seconds for `duration` seconds (first sample = now).
func predict(duration: float, dt := 0.05) -> PackedVector3Array:
	var sim := Sim.new()
	sim.p = position
	sim.v = vel
	sim.s = spin
	sim.ft = _sim.ft
	sim.kn = _sim.kn
	sim.in_net = in_net
	return sim.run(duration, dt)


static func simulate(p0: Vector3, v0: Vector3, s0: Vector3, duration: float, dt := 0.05) -> PackedVector3Array:
	var sim := Sim.new()
	sim.p = p0
	sim.v = v0
	sim.s = s0
	return sim.run(duration, dt)


## The ball's equations of motion. Integrated with semi-implicit Euler at SUB_DT.
class Sim:
	var p := Vector3.ZERO
	var v := Vector3.ZERO
	var s := Vector3.ZERO            # angular velocity
	var ft := 0.0                    # time since the strike (knuckle wobble phase)
	var kn := 0.0                    # knuckle seed (0 = no wobble)
	var frame := true                # collide with posts, crossbar, nets and boards
	var in_net := false
	# events of the last advance() (the real ball turns them into signals)
	var ev_bounce := 0.0
	var ev_wood := 0.0
	var ev_wood_pt := Vector3.ZERO
	var ev_net := 0.0

	func run(duration: float, dt: float) -> PackedVector3Array:
		var out := PackedVector3Array()
		var n := int(ceil(duration / dt - 1e-4))
		out.resize(n + 1)
		out[0] = p
		for i in n:
			advance(dt)
			out[i + 1] = p
		return out

	func advance(dt: float) -> void:
		var n := maxi(1, int(ceil(dt / Ball.SUB_DT - 1e-3)))
		var h := dt / float(n)
		for i in n:
			_sub(h)

	func _sub(h: float) -> void:
		var R := Ball.RADIUS
		var speed := v.length()
		var contact := p.y <= R + 0.004 and v.y <= 0.08
		var acc := Vector3(0.0, -Ball.GRAVITY, 0.0)
		if speed > 0.02:
			var w := s.length()
			var sp := 0.0
			if not contact and speed > 0.5:
				sp = minf(R * w / speed, 3.0)
			acc -= v * (speed * Ball.AERO_K * Ball.drag_cd(speed, sp))
			if not contact:
				if w > 0.5:
					acc += (s / w).cross(v) * (speed * Ball.AERO_K * Ball.lift_cl(sp))
				if kn > 0.0 and speed > 16.0 and sp < 0.07:
					acc += _knuckle(speed, sp)
		if contact:
			acc.y = 0.0  # the grass carries the ball
		v += acc * h
		var p0 := p
		p += v * h
		ft += h
		if not contact:
			s *= 1.0 / (1.0 + (0.03 + 0.005 * speed) * h)
		if p.y <= R:
			if v.y < -Ball.BOUNCE_MIN:
				_bounce()
			else:
				p.y = R
				v.y = 0.0
				_roll(h)
		if frame:
			_frame(p0, h)

	## irregular side force of a knuckling ball (smooth pseudo-random direction,
	## fading with spin and below ~20 m/s)
	func _knuckle(speed: float, sp: float) -> Vector3:
		var amt := Ball.AERO_K * speed * speed * 0.05 * clampf((speed - 16.0) / 6.0, 0.0, 1.0) * (1.0 - sp / 0.07)
		var ph := kn * 6.283 + ft * 7.5 + 1.8 * sin(ft * 3.7 + kn * 11.0)
		var d := v / speed
		var side := Vector3(d.z, 0.0, -d.x)
		var sl := side.length()
		if sl < 1e-3:
			return Vector3.ZERO
		return (side / sl * cos(ph) + Vector3.UP * (0.6 * sin(ph))) * amt

	## impact on the grass: restitution + friction impulse at the contact point
	func _bounce() -> void:
		var R := Ball.RADIUS
		var vn := -v.y
		var e := Ball.restitution(vn)
		p.y = R + (R - p.y) * e
		v.y = vn * e
		var slip := Vector3(v.x + R * s.z, 0.0, v.z - R * s.x)
		var sl := slip.length()
		if sl > 1e-4:
			_friction(slip / sl, minf(Ball.BOUNCE_MU * (1.0 + e) * vn, sl / 2.5))
		s.y *= 0.75
		ev_bounce = maxf(ev_bounce, vn)

	## velocity change dv against the slip direction at the contact point, with the
	## matching change of spin (thin spherical shell)
	func _friction(dir: Vector3, dv: float) -> void:
		v.x -= dir.x * dv
		v.z -= dir.z * dv
		var k := dv / (Ball.INERTIA_FACTOR * Ball.RADIUS)
		s.x += dir.z * k
		s.z -= dir.x * k

	## ball on the grass: skid until it rolls, rolling resistance, sidespin dies
	func _roll(h: float) -> void:
		var R := Ball.RADIUS
		var slip := Vector3(v.x + R * s.z, 0.0, v.z - R * s.x)
		var sl := slip.length()
		var rolling := true
		if sl > 0.03:
			var need := sl / 2.5
			var dv := minf(Ball.SLIDE_MU * Ball.GRAVITY * h, need)
			_friction(slip / sl, dv)
			rolling = dv >= need - 1e-6
		var gs := sqrt(v.x * v.x + v.z * v.z)
		if gs > 0.03:
			var dec := (Ball.ROLL_RESIST + Ball.ROLL_RESIST_V * gs) * h
			var f := maxf(0.0, gs - dec) / gs
			v.x *= f
			v.z *= f
			if rolling:
				s.x = v.z / R
				s.z = -v.x / R
		elif sl < 0.08:
			v.x = 0.0
			v.z = 0.0
			s.x = 0.0
			s.z = 0.0
		s.y *= 1.0 / (1.0 + 2.5 * h)

	# ---------------------------------------------------------------- goal frame
	func _frame(p0: Vector3, h: float) -> void:
		var ax := absf(p.x)
		if ax > Pitch.HALF_LENGTH - 2.5 and ax < Pitch.HALF_LENGTH + Pitch.GOAL_DEPTH + 1.0 and absf(p.z) < Pitch.GOAL_HALF_WIDTH + 1.2 and p.y < Pitch.GOAL_HEIGHT + 1.0:
			var side := 1.0 if p.x > 0.0 else -1.0
			var gx := Pitch.HALF_LENGTH * side
			_post(p0, h, gx, -Pitch.GOAL_HALF_WIDTH)
			_post(p0, h, gx, Pitch.GOAL_HALF_WIDTH)
			_bar(p0, h, gx)
			_net(side, gx)
		_boards()

	## swept collision with a vertical post (circle in the x-z plane)
	func _post(p0: Vector3, h: float, cx: float, cz: float) -> void:
		var rr := Pitch.POST_RADIUS + Ball.RADIUS
		var ax := p0.x - cx
		var az := p0.z - cz
		var c := ax * ax + az * az - rr * rr
		if c > 0.0:
			var dx := p.x - p0.x
			var dz := p.z - p0.z
			var a := dx * dx + dz * dz
			if a < 1e-10:
				return
			var b := 2.0 * (ax * dx + az * dz)
			var disc := b * b - 4.0 * a * c
			if disc < 0.0:
				return
			var t := (-b - sqrt(disc)) / (2.0 * a)
			if t < 0.0 or t > 1.0:
				return
			var hp := p0.lerp(p, t)
			if hp.y > Pitch.GOAL_HEIGHT + 0.02:
				return
			_hit(Vector3(hp.x - cx, 0.0, hp.z - cz) / rr, hp, (1.0 - t) * h)
		else:
			# already touching (slow ball resting against the post)
			var bx := p.x - cx
			var bz := p.z - cz
			var d := sqrt(bx * bx + bz * bz)
			if d >= rr or d < 1e-5 or p.y > Pitch.GOAL_HEIGHT + 0.02:
				return
			var n := Vector3(bx / d, 0.0, bz / d)
			p.x = cx + n.x * rr
			p.z = cz + n.z * rr
			_hit(n, p, 0.0)

	## swept collision with the crossbar (circle in the x-y plane)
	func _bar(p0: Vector3, h: float, cx: float) -> void:
		var cy := Pitch.GOAL_HEIGHT
		var rr := Pitch.POST_RADIUS + Ball.RADIUS
		var ax := p0.x - cx
		var ay := p0.y - cy
		var c := ax * ax + ay * ay - rr * rr
		if c > 0.0:
			var dx := p.x - p0.x
			var dy := p.y - p0.y
			var a := dx * dx + dy * dy
			if a < 1e-10:
				return
			var b := 2.0 * (ax * dx + ay * dy)
			var disc := b * b - 4.0 * a * c
			if disc < 0.0:
				return
			var t := (-b - sqrt(disc)) / (2.0 * a)
			if t < 0.0 or t > 1.0:
				return
			var hp := p0.lerp(p, t)
			if absf(hp.z) > Pitch.GOAL_HALF_WIDTH + 0.02:
				return
			_hit(Vector3(hp.x - cx, hp.y - cy, 0.0) / rr, hp, (1.0 - t) * h)
		else:
			var bx := p.x - cx
			var by := p.y - cy
			var d := sqrt(bx * bx + by * by)
			if d >= rr or d < 1e-5 or absf(p.z) > Pitch.GOAL_HALF_WIDTH + 0.02:
				return
			var n := Vector3(bx / d, by / d, 0.0)
			p.x = cx + n.x * rr
			p.y = cy + n.y * rr
			_hit(n, p, 0.0)

	func _hit(n: Vector3, hp: Vector3, rest: float) -> void:
		var vn := v.dot(n)
		if vn >= 0.0:
			return
		var vt := v - n * vn
		v = vt * 0.88 - n * (vn * Ball.POST_E)
		s *= 0.55
		p = hp + n * 0.002 + v * rest
		if -vn > ev_wood:
			ev_wood = -vn
			ev_wood_pt = hp

	## the net: an absorbing box behind the goal line (slanted back net)
	func _net(side: float, gx: float) -> void:
		var R := Ball.RADIUS
		var depth_in := (p.x - gx) * side
		if depth_in > 0.0 and depth_in < Pitch.GOAL_DEPTH and absf(p.z) < Pitch.GOAL_HALF_WIDTH + 0.05 and p.y < Pitch.GOAL_HEIGHT + 0.05:
			in_net = true
		var y_frac := clampf(p.y / Pitch.GOAL_HEIGHT, 0.0, 1.0)
		var back_at_y := lerpf(Pitch.GOAL_DEPTH, 1.0, y_frac)
		if absf(p.z) < Pitch.GOAL_HALF_WIDTH and p.y < Pitch.GOAL_HEIGHT and depth_in > 0.0:
			if depth_in > back_at_y - R and v.x * side > 0.0:
				var sx := absf(v.x)
				p.x = gx + (back_at_y - R) * side
				v.x = -v.x * 0.12
				v.y *= 0.5
				v.z *= 0.5
				s *= 0.3
				ev_net = maxf(ev_net, sx)
			if absf(p.z) > Pitch.GOAL_HALF_WIDTH - R and v.z * signf(p.z) > 0.0:
				var sz := absf(v.z)
				p.z = (Pitch.GOAL_HALF_WIDTH - R) * signf(p.z)
				v.z = -v.z * 0.12
				v.x *= 0.6
				ev_net = maxf(ev_net, sz)
			if p.y > Pitch.GOAL_HEIGHT - R and v.y > 0.0:
				p.y = Pitch.GOAL_HEIGHT - R
				v.y = -v.y * 0.1
				v.x *= 0.6
				v.z *= 0.6
		elif depth_in > 0.0 and depth_in < Pitch.GOAL_DEPTH + R:
			# netting hit from outside (side netting / roof)
			if absf(p.z) < Pitch.GOAL_HALF_WIDTH + R and absf(p.z) > Pitch.GOAL_HALF_WIDTH - 0.01 and p.y < Pitch.GOAL_HEIGHT:
				if v.z * signf(p.z) < 0.0:
					p.z = (Pitch.GOAL_HALF_WIDTH + R) * signf(p.z)
					v.z = -v.z * 0.15
					v.x *= 0.6
					ev_net = maxf(ev_net, absf(v.z) * 6.0)
			elif absf(p.z) < Pitch.GOAL_HALF_WIDTH and p.y < Pitch.GOAL_HEIGHT + R and p.y > Pitch.GOAL_HEIGHT and v.y < 0.0:
				p.y = Pitch.GOAL_HEIGHT + R
				v.y = -v.y * 0.15
				v.x *= 0.7
				v.z *= 0.7

	## advertising boards around the run-off
	func _boards() -> void:
		if p.y > 1.0:
			return
		var bx := Pitch.HALF_LENGTH + Pitch.RUNOFF_END - 0.3
		var bz := Pitch.HALF_WIDTH + Pitch.RUNOFF_SIDE - 0.3
		if absf(p.x) > bx and v.x * signf(p.x) > 0.0:
			p.x = bx * signf(p.x)
			v.x = -v.x * 0.35
			v.z *= 0.7
		if absf(p.z) > bz and v.z * signf(p.z) > 0.0:
			p.z = bz * signf(p.z)
			v.z = -v.z * 0.35
			v.x *= 0.7
