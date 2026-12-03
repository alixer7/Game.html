class_name KickSolver
extends RefCounted
## Computes kick velocities that land the ball where intended, using the same physics
## model as Ball (rolling resistance, drag crisis, gravity, Magnus curl).


## speed of a rolling ball after travelling `dist` metres from initial speed v0
## (returns -1 if it stops before)
static func roll_speed_after(v0: float, dist: float) -> float:
	var v := v0
	var x := 0.0
	var dt := 0.01
	while x < dist:
		if v <= 0.05:
			return -1.0
		var cd := lerpf(0.45, 0.2, smoothstep(9.0, 16.0, v))
		var k := 0.5 * Ball.AIR_DENSITY * cd * Ball.AREA / Ball.MASS
		var a := Ball.ROLL_RESIST + Ball.ROLL_RESIST_V * v + k * v * v
		x += v * dt
		v -= a * dt
	return v


## time for a rolling ball to cover `dist` (INF if it stops before)
static func roll_time(v0: float, dist: float) -> float:
	var v := v0
	var x := 0.0
	var t := 0.0
	var dt := 0.01
	while x < dist:
		if v <= 0.05:
			return INF
		var cd := lerpf(0.45, 0.2, smoothstep(9.0, 16.0, v))
		var k := 0.5 * Ball.AIR_DENSITY * cd * Ball.AREA / Ball.MASS
		x += v * dt
		v -= (Ball.ROLL_RESIST + Ball.ROLL_RESIST_V * v + k * v * v) * dt
		t += dt
	return t


## initial speed for a ground pass that still has `arrive` m/s after `dist` metres
static func ground_speed_for(dist: float, arrive: float) -> float:
	var lo := arrive
	var hi := 45.0
	for i in 22:
		var mid := (lo + hi) * 0.5
		var v := roll_speed_after(mid, dist)
		if v < 0.0 or v < arrive:
			lo = mid
		else:
			hi = mid
	return hi


## Ground pass velocity (with rolling spin) from p0 towards target.
static func ground_pass(p0: Vector3, target: Vector3, arrive := 6.0) -> Array:
	var d := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := d.length()
	var dir := d / maxf(dist, 1e-3)
	var v0 := ground_speed_for(dist, arrive)
	var vel := dir * v0
	# a touch of loft for long ground passes looks natural (ball skims for a moment)
	vel.y = clampf((v0 - 14.0) * 0.08, 0.0, 1.2)
	var spin := Vector3(vel.z, 0.0, -vel.x) / Ball.RADIUS
	return [vel, spin]


## Where (and when) the trajectory first crosses the vertical plane through `target`
## perpendicular to the horizontal direction p0 -> target. Returns [point, time] or [].
static func _crossing(p0: Vector3, v0: Vector3, spin: Vector3, target: Vector3, max_t := 6.0) -> Array:
	var sim := Ball._SimBall.new()
	sim.p = p0
	sim.v = v0
	sim.s = spin
	var n := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := n.length()
	n /= maxf(dist, 1e-3)
	var dt := 0.01
	var t := 0.0
	var prev := p0
	while t < max_t:
		sim.advance(dt)
		t += dt
		var proj := (sim.p - p0).dot(n)
		if proj >= dist:
			var prev_proj := (prev - p0).dot(n)
			var u := (dist - prev_proj) / maxf(proj - prev_proj, 1e-5)
			return [prev.lerp(sim.p, u), t - dt + dt * u]
		if sim.v.length() < 0.3 and sim.p.y <= Ball.RADIUS + 0.01:
			return []
		prev = sim.p
	return []


## Initial velocity of magnitude `speed` whose path passes through `target` (shots,
## lobs, crosses). `spin` adds curl / backspin. Shooting-method iteration.
static func aim_through(p0: Vector3, target: Vector3, speed: float, spin := Vector3.ZERO, loft_bias := 0.0) -> Vector3:
	var aim_pt := target + Vector3(0.0, loft_bias, 0.0)
	var best := (target - p0).normalized() * speed
	var best_err := INF
	for i in 10:
		var dir := (aim_pt - p0).normalized()
		var v := dir * speed
		var res := _crossing(p0, v, spin, target)
		if res.is_empty():
			# too weak / lands short: aim higher
			aim_pt.y += maxf(1.0, p0.distance_to(target) * 0.15)
			continue
		var hit: Vector3 = res[0]
		var err := target - hit
		var e := err.length()
		if e < best_err:
			best_err = e
			best = v
		if e < 0.04:
			break
		aim_pt += err
	return best


## Lofted ball that comes down at `target` (first landing near target, height ~ h_target)
## launched at elevation `elev` (radians). Returns velocity.
static func lob_to(p0: Vector3, target: Vector3, elev: float, spin := Vector3.ZERO, h_target := Ball.RADIUS) -> Vector3:
	var d := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := d.length()
	var dir := d / maxf(dist, 1e-3)
	var lo := 2.0
	var hi := 45.0
	var best := dir * 10.0
	for i in 24:
		var mid := (lo + hi) * 0.5
		var v := dir * (mid * cos(elev)) + Vector3.UP * (mid * sin(elev))
		var reach := _descend_reach(p0, v, spin, h_target, dir)
		best = v
		if reach < dist:
			lo = mid
		else:
			hi = mid
	return best


## horizontal distance along dir at which the ball comes down through height h
static func _descend_reach(p0: Vector3, v0: Vector3, spin: Vector3, h: float, dir: Vector3) -> float:
	var sim := Ball._SimBall.new()
	sim.p = p0
	sim.v = v0
	sim.s = spin
	var dt := 0.01
	var t := 0.0
	var prev := p0
	while t < 8.0:
		sim.advance(dt)
		t += dt
		if sim.v.y < 0.0 and sim.p.y <= h:
			var u := (prev.y - h) / maxf(prev.y - sim.p.y, 1e-5)
			var p := prev.lerp(sim.p, clampf(u, 0.0, 1.0))
			return (p - p0).dot(dir)
		prev = sim.p
	return (sim.p - p0).dot(dir)


## flight time of a lofted ball until it comes down to height h
static func flight_time(p0: Vector3, v0: Vector3, spin: Vector3, h := Ball.RADIUS) -> float:
	var sim := Ball._SimBall.new()
	sim.p = p0
	sim.v = v0
	sim.s = spin
	var dt := 0.01
	var t := 0.0
	while t < 8.0:
		sim.advance(dt)
		t += dt
		if sim.v.y < 0.0 and sim.p.y <= h:
			return t
	return t


## Predicts where a moving receiver should get a ground pass: iterates on the ball's
## travel time. Returns [target_point, travel_time].
static func lead_target(p0: Vector3, recv_pos: Vector3, recv_vel: Vector3, arrive: float, lead_scale := 1.0) -> Array:
	var target := recv_pos
	var t := 0.0
	for i in 4:
		var dist := Vector3(target.x - p0.x, 0.0, target.z - p0.z).length()
		var v0 := ground_speed_for(dist, arrive)
		t = roll_time(v0, dist)
		if t == INF:
			t = dist / maxf(arrive, 1.0)
		target = recv_pos + recv_vel * t * lead_scale
		target = Pitch.clamp_to_pitch(target, -0.5)
	return [target, t]
